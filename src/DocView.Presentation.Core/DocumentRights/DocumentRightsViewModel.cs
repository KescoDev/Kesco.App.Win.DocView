using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Независимое состояние DocUserListDialog только для чтения; одно собственное чтение порции без изменения разрешений и получателей.</summary>
/// <remarks>Created for a captured source card only when the property Rights action opens. View requests viewport
/// pages of 100; obsolete page rows are cleared before I/O. Commands/cancellation are observed, owner drains disposal.
/// State notifications occur on the calling presentation context, without framework types or timers.</remarks>
public sealed class DocumentRightsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private bool stopping;
    private Task? disposal;
    /// <summary>Идентификатор документа для заголовка и автоматизации; каждая порция повторно проверяет зафиксированное происхождение.</summary>
    public int DocumentId { get; }
    /// <summary>Только текущая видимая порция сотрудников; недоступные полномочия очищают её.</summary>
    public DocumentRightsPage? Page { get; private set; }
    /// <summary>Текущее смещение видимой порции.</summary>
    public int Offset { get; private set; }
    /// <summary>Безопасное состояние чтения, прав или ошибки.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Одно принятое чтение; параметр — необязательное неотрицательное смещение порции.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Фиксирует происхождение и идентификатор без загрузки имён сотрудников до появления представления.</summary>
    public DocumentRightsViewModel(DocumentRightsService service, DocumentReadContext context, int documentId, ILogger<DocumentRightsViewModel> logger)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); DocumentId = documentId;
        LoadCommand = new(async (value, token) =>
        {
            Offset = value switch { null => 0, int offset when offset >= 0 => offset, _ => throw new ArgumentException("Invalid rights viewport.") };
            Page = null; Status = "Загрузка списка прав…"; Changed();
            try
            {
                var page = await service.ReadAsync(context, documentId, new(Offset, 100), token); token.ThrowIfCancellationRequested();
                Page = page; Status = page is null ? "Документ или права недоступны." : page.Items.Count == 0 ? "Сотрудники с правами не найдены." : "";
            }
            catch (DocumentContentException error) { Status = error.Message; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { Status = "Загрузка отменена."; }
            finally { Changed(); }
        }, logger, _ => !stopping);
    }
    private void Changed() { if (!stopping) PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Отменяет и ожидает собственное чтение порции до исчезновения окна.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; await LoadCommand.DisposeAsync(); Page = null; PropertyChanged = null; }
}
