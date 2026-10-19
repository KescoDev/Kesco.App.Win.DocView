using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable owner of one standalone document's exact read origin, details and independent preview state.</summary>
/// <remarks>The window supplies a borrowed Application details-read delegate, never SQL or a UI control.
/// Initial load and notification/manual refresh share one latest-operation slot. Refresh revalidates catalog
/// and details; null/revocation or failure clears old pixels. No work membership/read mark/write is created.
/// Caller owns every returned task and must drain this controller before its composition-owned session registry.</remarks>
public sealed class DocumentWindowViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read;
    private readonly LatestOperation loading = new();
    private readonly Func<MessageViewModel>? messageFactory;
    private MessageViewModel? messages;
    private int? displayActor;
    private int messagePosition;
    private DocumentDetails? details;
    private bool busy, closed;
    private string status = "";
    /// <summary>Captured authority; immutable for the entire standalone View lifetime.</summary>
    public DocumentReadContext Context { get; }
    /// <summary>Only this document may be displayed by the window.</summary>
    public int DocumentId { get; }
    /// <summary>Window-owned portable viewport; it borrows shared catalog/decoder resources through its registry lease.</summary>
    public PreviewViewModel Preview { get; }
    /// <summary>Lazy passive message controller; created only when the user requests the source InfoGrid.</summary>
    public MessageViewModel? Messages => messages;
    /// <summary>Legacy SubForm layout: zero hidden, one left, two below; independent of another document window.</summary>
    public int MessagePosition => messagePosition;
    /// <summary>Reauthorized metadata or null after failure/revocation.</summary>
    public DocumentDetails? Details => details;
    /// <summary>Current owned read/preview task remains active.</summary>
    public bool IsBusy => busy;
    /// <summary>Only a loaded captured card may initiate a child editor; Application still decides every write capability.</summary>
    public bool CanOpenActions => !closed && !busy && details is not null;
    /// <summary>Safe capability/authorization error; no driver detail.</summary>
    public string Status => status;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Owns the supplied fresh preview; read adapter remains borrowed.</summary>
    public DocumentWindowViewModel(DocumentReadContext context, int documentId, PreviewViewModel preview,
        Func<DocumentReadContext, int, CancellationToken, Task<DocumentDetails?>> read, Func<MessageViewModel>? messageFactory = null)
    { ArgumentNullException.ThrowIfNull(context); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); Context = context; DocumentId = documentId; Preview = preview; this.read = read; this.messageFactory = messageFactory; Preview.PropertyChanged += PreviewDisplayChanged; }
    /// <summary>Owner publishes the already-authorized principal from its own root; this affects display only, never document access.</summary>
    public void SetMessageDisplayActor(int? actorId)
    {
        if (closed || displayActor == actorId) return;
        displayActor = actorId; UpdateMessageDisplay();
    }
    private void PreviewDisplayChanged(object? sender, PropertyChangedEventArgs args) { if (!closed) UpdateMessageDisplay(); }
    private void UpdateMessageDisplay() => messages?.SetDisplayContext(displayActor, Preview.ContentContext, Preview.SelectedImage);
    /// <summary>Shows/hides passive messages through the source layout choices, without read marks or document writes.</summary>
    public async Task SetMessagePositionAsync(int position)
        => await SetMessagePositionAsync(position,default);
    /// <summary>Changes only immediate panel geometry, independent of an older provider read.</summary>
    public void RequestMessagePosition(int position)
    {
        if (position is < 0 or > 2) throw new ArgumentOutOfRangeException(nameof(position)); if (closed) return;
        if (position > 0 && messages is null) messages = messageFactory?.Invoke();
        if(messagePosition != position) { messagePosition = position; Changed(); }
    }
    /// <summary>Owner-phase passive load; latest layout owners may cancel an obsolete read without touching rendering/writes.</summary>
    public async Task SetMessagePositionAsync(int position,CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();if(closed)return;
        RequestMessagePosition(position);
        if (messages is null) return;
        if (position == 0) await messages.SetVisibleAsync(false,cancellationToken);
        else
        {
            bool reopeningBound = !messages.IsVisible && messages.HasContext;
            if (!messages.IsVisible) await messages.SetVisibleAsync(true,cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (details is not null && !reopeningBound) await messages.SelectContextAsync(Context, DocumentId,cancellationToken);
        }
        cancellationToken.ThrowIfCancellationRequested();
    }
    /// <summary>Loads or refreshes under the original scope; notification owner may cancel its current phase.</summary>
    public Task RefreshAsync(CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask;
        var previous = details;
        return loading.RunAsync(async ct =>
        {
            if (previous is null)
            {
                var current = await read(Context, DocumentId, ct); Validate(current);
                if (current is not null) await Preview.RunContentSelectionAsync(() => Preview.SelectContextAsync(Context, current, ct),
                    () => messages is not null && messagePosition > 0 ? messages.SelectContextAsync(Context, DocumentId, ct) : Task.CompletedTask,
                    () => !closed && !ct.IsCancellationRequested);
                else { Preview.Clear(); messages?.Clear(); }
                return current;
            }
            var media = Preview.RefreshContextAsync(Context, previous, ct); var header = read(Context, DocumentId, ct);
            try
            {
                await Task.WhenAll(media, header, messages is not null && messagePosition > 0 ? messages.RefreshCurrentAsync(ct) : Task.CompletedTask);
                var current = await header; Validate(current); if (current is null) { Preview.Clear(); messages?.Clear(); }
                return current;
            }
            catch { Preview.Clear(); messages?.Clear(); throw; }
        }, value => { details = value; status = value is null ? "Документ больше недоступен в исходном контексте." : ""; Changed(); },
        _ => { details = null; Preview.Clear(); messages?.Clear(); status = "Не удалось обновить документ."; Changed(); }, value => { busy = value; Changed(); }, token);
    }
    private void Validate(DocumentDetails? value) { if (value is not null && value.DocumentId != DocumentId) throw new InvalidDataException("Wrong standalone document."); }
    /// <summary>Applies an explicit source image/page request to this already authorized window, preserving its transition guard.</summary>
    public async Task ApplyLaunchSelectionAsync(int? imageId, int page, CancellationToken token)
    {
        if (closed || details is null || busy || page <= 0) throw new LegacyLaunchException("LaunchDocumentNotReady");
        await LegacyPreviewLaunchSelection.ApplyAsync(Preview, imageId, page, token);
    }
    private void Changed() { UpdateMessageDisplay(); PropertyChanged?.Invoke(this, new(null)); }
    /// <summary>Cancels/drains metadata and all view requests, then releases only this window's decoder lease.</summary>
    public async ValueTask DisposeAsync()
    {
        if (closed) return; closed = true; Preview.PropertyChanged -= PreviewDisplayChanged; loading.Cancel(); Preview.Clear(); messages?.Clear();
        try { await loading.DisposeAsync(); }
        finally { try { if (messages is not null) await messages.DisposeAsync(); } finally { await Preview.DisposeAsync(); } }
    }
}

