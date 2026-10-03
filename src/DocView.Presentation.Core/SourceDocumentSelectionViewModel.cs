using System.ComponentModel;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>A reviewed read-only query and retained source draft; produced only after the search ViewModel's explicit review.</summary>
public sealed record ReviewedDocumentSelection(string Xml, FoundCriteriaSearch Query, string Summary);
/// <summary>An explicit picker decision; Retry reopens the retained draft rather than manufacturing a different search.</summary>
public sealed record DocumentSelectionDecision(bool Retry, DocumentDetails? Selected);
/// <summary>Neutral navigation adapters for owned editor, zero-result confirmation and picker windows.</summary>
/// <remarks>Implementations create/close their framework windows, propagate cancellation, and complete on actual closure.
/// Pick must invoke the supplied controller's final acceptance revalidation, not return a bare grid identity.</remarks>
public sealed record DocumentSelectionViews(
    Func<int, string, CancellationToken, Task<ReviewedDocumentSelection?>> Edit,
    Func<CancellationToken, Task<bool>> ConfirmRetry,
    Func<SearchDocumentPickerViewModel, string, CancellationToken, Task<DocumentSelectionDecision>> Pick);

/// <summary>Portable MVVM workflow for source DocBlock selection, retained XML and explicit zero-results retry.</summary>
/// <remarks>Created per selection request by the parent ViewModel/UI composition; caller owns and awaits ChooseAsync.
/// Runs on the presentation context; does not know any Window, Dispatcher or browser. No found-set writes,
/// automatic selection, retries or message reading. Each picker is disposed before retry/return and every
/// UI port observes the caller's cancellation and finite owner shutdown contract.</remarks>
public sealed class SourceDocumentSelectionViewModel(SearchEntryDrafts drafts, SearchResultsBrowser results,
    DocumentSelectionViews views, ILogger logger) : INotifyPropertyChanged
{
    /// <summary>Visible orchestration state; another framework can render it without copying the search loop.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Retained detached editor XML, including the user's latest reviewed query.</summary>
    public string DraftXml { get; private set; } = SearchEntryDrafts.Empty;
    /// <summary>Exact reviewed query origin of the accepted anchor; null for cancellation/retry/failure.</summary>
    public AdHocQueryDocumentContext? SelectedContext { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Runs one explicit selection intent; overlapping invocation on the same workflow is rejected.</summary>
    public async Task<DocumentDetails?> ChooseAsync(int employeeId, string text, CancellationToken token)
    {
        if (IsBusy) throw new InvalidOperationException("Selection workflow already active.");
        IsBusy = true; SelectedContext = null; IDisposable? scope = null; var elapsed = Stopwatch.StartNew();
        try { scope = logger.BeginScope(new Dictionary<string, object?> { { "OperationId", Guid.NewGuid() }, { "Operation", "SourceDocumentSelection" }, { "EmployeeId", employeeId } }); } catch {/* Logging cannot prevent navigation or leave the workflow busy. */}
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
