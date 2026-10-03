using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable read-only DocUserListDialog state; one owned page read and no grant/recipient mutations.</summary>
/// <remarks>Created for a captured source card only when the property Rights action opens. View requests viewport
/// pages of 100; obsolete page rows are cleared before I/O. Commands/cancellation are observed, owner drains disposal.
/// State notifications occur on the calling presentation context, without framework types or timers.</remarks>
public sealed class DocumentRightsViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private bool stopping;
    private Task? disposal;
    /// <summary>Document identity for title/automation; every page rechecks its captured origin.</summary>
    public int DocumentId { get; }
    /// <summary>Only the current employee viewport; unavailable authority clears it.</summary>
    public DocumentRightsPage? Page { get; private set; }
    /// <summary>Current viewport offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Safe read/permission/error status.</summary>
    public string Status { get; private set; } = "";
    /// <summary>One accepted read; parameter is an optional nonnegative page offset.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures origin/identity without loading employee names until the View becomes visible.</summary>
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
    /// <summary>Cancels/joins the owned page read before the window disappears.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync() { stopping = true; await LoadCommand.DisposeAsync(); Page = null; PropertyChanged = null; }
}
