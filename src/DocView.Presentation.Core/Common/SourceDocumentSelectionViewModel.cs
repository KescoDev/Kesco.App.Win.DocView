using System.ComponentModel;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Проверенный запрос только для чтения и сохранённый исходный черновик; создаются только после явной проверки моделью поиска.</summary>
public sealed record ReviewedDocumentSelection(string Xml, FoundCriteriaSearch Query, string Summary);
/// <summary>Явное решение выбора; повтор открывает сохранённый черновик, не создавая другой поиск.</summary>
public sealed record DocumentSelectionDecision(bool Retry, DocumentDetails? Selected);
/// <summary>Независимые адаптеры навигации для собственных окон редактора, подтверждения нулевого результата и выбора.</summary>
/// <remarks>Implementations create/close their framework windows, propagate cancellation, and complete on actual closure.
/// Pick must invoke the supplied controller's final acceptance revalidation, not return a bare grid identity.</remarks>
public sealed record DocumentSelectionViews(
    Func<int, string, CancellationToken, Task<ReviewedDocumentSelection?>> Edit,
    Func<CancellationToken, Task<bool>> ConfirmRetry,
    Func<SearchDocumentPickerViewModel, string, CancellationToken, Task<DocumentSelectionDecision>> Pick);

/// <summary>Независимый от среды процесс MVVM исходного выбора DocBlock, сохранённого XML и явного повтора при нулевом результате.</summary>
/// <remarks>Created per selection request by the parent ViewModel/UI composition; caller owns and awaits ChooseAsync.
/// Runs on the presentation context; does not know any Window, Dispatcher or browser. No found-set writes,
/// automatic selection, retries or message reading. Each picker is disposed before retry/return and every
/// UI port observes the caller's cancellation and finite owner shutdown contract.</remarks>
public sealed class SourceDocumentSelectionViewModel(SearchEntryDrafts drafts, SearchResultsBrowser results,
    DocumentSelectionViews views, ILogger logger) : INotifyPropertyChanged
{
    /// <summary>Видимое состояние координации; другая среда отображает его без копирования цикла поиска.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Сохранённый независимый XML редактора, включая последний проверенный пользователем запрос.</summary>
    public string DraftXml { get; private set; } = SearchEntryDrafts.Empty;
    /// <summary>Точное происхождение проверенного запроса принятой опоры; null при отмене, повторе и ошибке.</summary>
    public AdHocQueryDocumentContext? SelectedContext { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Выполняет одно явное намерение выбора; перекрывающийся вызов того же процесса отклоняется.</summary>
    public async Task<DocumentDetails?> ChooseAsync(int employeeId, string text, CancellationToken token)
    {
        if (IsBusy) throw new InvalidOperationException("Selection workflow already active.");
        IsBusy = true; SelectedContext = null; IDisposable? scope = null; var elapsed = Stopwatch.StartNew();
        try { scope = logger.BeginScope(new Dictionary<string, object?> { { "OperationId", Guid.NewGuid() }, { "Operation", "SourceDocumentSelection" }, { "EmployeeId", employeeId } }); } catch {/* Журналирование не может препятствовать навигации или оставлять процесс занятым. */}
        try
        {
            PropertyChanged?.Invoke(this, new(null));
            DraftXml = await drafts.FromTextAsync(text, token);
            while (!token.IsCancellationRequested)
            {
                var reviewed = await views.Edit(employeeId, DraftXml, token); token.ThrowIfCancellationRequested();
                if (reviewed is null) return null; DraftXml = reviewed.Xml; PropertyChanged?.Invoke(this, new(nameof(DraftXml)));
                await using var picker = new SearchDocumentPickerViewModel(results, employeeId, reviewed.Query);
                await picker.LoadPageAsync(token: token); token.ThrowIfCancellationRequested();
                if (picker.Loaded && picker.Documents.Count == 0)
                { if (await views.ConfirmRetry(token)) continue; return null; }
                var decision = await views.Pick(picker, reviewed.Summary, token); token.ThrowIfCancellationRequested();
                if (decision.Retry) continue; if (decision.Selected is not null) SelectedContext = picker.Context; return decision.Selected;
            }
            token.ThrowIfCancellationRequested(); return null;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) { try { logger.LogError(error, "Read-only document selection failed"); } catch { } throw; }
        finally
        {
            IsBusy = false; PropertyChanged?.Invoke(this, new(null));
            try { logger.LogDebug("Read-only document selection ended in {ElapsedMs} ms", elapsed.ElapsedMilliseconds); scope?.Dispose(); } catch { }
        }
    }
}
