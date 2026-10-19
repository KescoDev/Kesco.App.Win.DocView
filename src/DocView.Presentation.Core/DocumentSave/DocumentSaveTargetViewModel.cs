using System.ComponentModel;
using System.Diagnostics;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Lazy metadata-only stand target selection with fresh full-revision acceptance and owned cancellation.</summary>
/// <remarks>The standalone selector calls these commands on its serialized presentation context. One read
/// at a time has a30-second deadline; close cancels/joins every owned task. No decoding, persistence write,
/// draft disposition or operation-handle change occurs. Cancel retains the root's prior selection.</remarks>
public sealed class DocumentSaveTargetViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly IDocumentSaveTargetCatalog catalog;
    private readonly SimulatorDocumentContext origin;
    private readonly ILogger logger;
    private CancellationTokenSource? active;
    private DocumentMergeFacts? facts;
    private DocumentPropertySnapshot? selectedDocument;
    private DocumentImageMetadata? selectedImage;
    private bool closing;
    private int offset;
    private bool hasMore;
    private Task? shutdown;

    /// <summary>Creates an empty chooser; dependencies are borrowed from the existing stand runtime.</summary>
    public DocumentSaveTargetViewModel(IDocumentSaveTargetCatalog catalog, SimulatorDocumentContext origin,
        ILogger<DocumentSaveTargetViewModel> logger)
    {
        this.catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        this.origin = origin ?? throw new ArgumentNullException(nameof(origin)); this.logger = logger;
        LoadCommand = Command(ct => LoadAsync(0, ct), () => true);
        NextCommand = Command(ct => LoadAsync(offset + 32, ct), () => hasMore);
        PreviousCommand = Command(ct => LoadAsync(offset - 32, ct), () => offset > 0);
        ReadDocumentCommand = Command(ReadDocumentAsync, () => SelectedDocument is not null);
        AcceptCommand = Command(AcceptAsync, () => facts is not null && SelectedImage is not null);
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Current bounded page, without image bytes or eager document images.</summary>
    public IReadOnlyList<DocumentPropertySnapshot> Documents { get; private set; } = [];
    /// <summary>Images loaded only for the selected document; UI virtualizes their rows.</summary>
    public IReadOnlyList<DocumentImageMetadata> Images { get; private set; } = [];
    /// <summary>Current metadata row; changing it invalidates prior image/acceptance state.</summary>
    public DocumentPropertySnapshot? SelectedDocument
    {
        get => selectedDocument;
        set
        {
            if (ReferenceEquals(value, selectedDocument) || IsBusy || closing) return;
            if (value is not null && !Documents.Contains(value)) throw new ArgumentException("Row is outside current page.");
            selectedDocument = value; facts = null; selectedImage = null; Images = []; Accepted = null; Notify();
        }
    }
    /// <summary>Exact member of the current full document facts; captions/positive IDs cannot inject another image.</summary>
    public DocumentImageMetadata? SelectedImage
    {
        get => selectedImage;
        set
        {
            if (ReferenceEquals(value, selectedImage) || IsBusy || closing) return;
            if (value is not null && !Images.Contains(value)) throw new ArgumentException("Image is outside current document.");
            selectedImage = value; Accepted = null; Notify();
        }
    }
    /// <summary>Non-authoritative exact selection published only after a fresh full revision match.</summary>
    public DocumentSaveTargetSelection? Accepted { get; private set; }
    /// <summary>Safe short status; raw catalog exceptions/private paths are never published.</summary>
    public string Status { get; private set; } = "Выберите документ и изображение.";
    /// <summary>Blocks overlapping reads and selection changes until observed completion.</summary>
    public bool IsBusy => active is not null;
    /// <summary>Allows metadata selection only while no owned read/acceptance is running.</summary>
    public bool CanChoose => !IsBusy && !closing;
    /// <summary>Initial or explicit refreshed metadata page.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Next bounded page; no accumulated unbounded result list.</summary>
    public AsyncUiCommand NextCommand { get; }
    /// <summary>Previous bounded page.</summary>
    public AsyncUiCommand PreviousCommand { get; }
    /// <summary>Reads images/facts only after explicit document selection.</summary>
    public AsyncUiCommand ReadDocumentCommand { get; }
    /// <summary>Rechecks the entire chosen snapshot before allowing the actual view to close with acceptance.</summary>
    public AsyncUiCommand AcceptCommand { get; }

    /// <summary>Replaces one metadata page and invalidates previous image choices without touching root selection.</summary>
    private async Task LoadAsync(int next, CancellationToken token)
    {
        var page = await catalog.ReadPageAsync(origin, next, token);
        token.ThrowIfCancellationRequested();
        if (page.Offset != next || page.Documents.IsDefault || page.Documents.Length > 32 ||
            page.Documents.Select(row => row.DocumentId).Distinct().Count() != page.Documents.Length ||
            page.Documents.Any(row => row.ActorId != origin.ActorId || row.DocumentId <= 0))
            throw new InvalidDataException("Invalid target page.");
        Documents = page.Documents; offset = next; hasMore = page.HasMore;
        selectedDocument = null; selectedImage = null; facts = null; Images = []; Accepted = null;
        Status = Documents.Count == 0 ? "В каталоге нет доступных документов." : "Выберите документ и изображение.";
    }
    /// <summary>Loads only the selected document's images after matching the original list row's full property revision.</summary>
    private async Task ReadDocumentAsync(CancellationToken token)
    {
        var captured = selectedDocument!;
        var current = await catalog.ReadTargetAsync(origin, captured.DocumentId, token);
        token.ThrowIfCancellationRequested();
        if (current is null || current.Origin != origin || !captured.HasSameRevision(current.Properties))
        { Status = "Документ изменился или недоступен. Обновите список."; return; }
        current.Validate(); facts = current; Images = current.Images;
        selectedImage = Images.FirstOrDefault(image => image.ImageId == current.MainImageId) ?? Images.FirstOrDefault();
        Status = Images.Count == 0 ? "В документе нет доступных изображений." : "Проверьте выбранное изображение.";
    }
    /// <summary>Publishes an exact detached choice only after all selected property/image/main facts still match.</summary>
    private async Task AcceptAsync(CancellationToken token)
    {
        var captured = new DocumentSaveTargetSelection(facts!, selectedImage!.ImageId); captured.Validate();
        var current = await catalog.ReadTargetAsync(origin, captured.Facts.Properties.DocumentId, token);
        token.ThrowIfCancellationRequested();
        if (current is null || !captured.Facts.HasSameRevision(current))
        { Status = "Выбранное изображение изменилось. Обновите список."; return; }
        current.Validate(); Accepted = new(current, captured.ImageId); Accepted.Validate(); Status = "Изображение выбрано.";
    }
    /// <summary>Serializes reads with an owned deadline and safe timing logs; errors never grant selection or write authority.</summary>
    private AsyncUiCommand Command(Func<CancellationToken, Task> action, Func<bool> allowed) => new(async (_, token) =>
    {
        var operation = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Completed";
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var request = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token); active = request; Notify();
        try { logger.LogInformation("Stand target observation {OperationId} started", operation); } catch { }
        try { await action(request.Token); }
        catch (OperationCanceledException) { outcome = "Cancelled"; Status = "Выбор отменён."; }
        catch (Exception error)
        {
            outcome = "Failed";
            Status = "Не удалось прочитать выбранный документ.";
            try { logger.LogWarning(new EventId(2447, "SavePresentationFailure"), error, "Stand target read failed with {ExceptionType}", error.GetType().Name); } catch { }
        }
        finally
        {
            try { logger.LogInformation("Stand target observation {OperationId} ended with {Outcome} in {ElapsedMs} ms", operation, outcome, watch.ElapsedMilliseconds); } catch { }
            active = null; Notify();
        }
    }, logger, _ => !closing && !IsBusy && allowed());
    private void Notify()
    {
        if (PropertyChanged is { } changed)
            foreach (PropertyChangedEventHandler subscriber in changed.GetInvocationList())
                try { subscriber(this, new(null)); } catch { /* A view failure cannot orphan the read or erase acceptance. */ }
        foreach (var command in new[] { LoadCommand, NextCommand, PreviousCommand, ReadDocumentCommand, AcceptCommand })
            try { command?.NotifyCanExecuteChanged(); } catch { /* Admission remains model-owned. */ }
    }
    /// <summary>Cancels and joins finite read/accept tasks; borrowed runtime and prior root selection remain untouched.</summary>
    public ValueTask DisposeAsync()
    {
        if (shutdown is not null) return new(shutdown);
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainObservedAsync(completion); return new(shutdown);
    }
    /// <summary>Installs one close observation before cancellation can reenter; observes all read and command completion.</summary>
    private async Task DrainObservedAsync(TaskCompletionSource completion)
    {
        try
        {
            closing = true; active?.Cancel();
            await Task.WhenAll(LoadCommand.ExecutionTask, NextCommand.ExecutionTask, PreviousCommand.ExecutionTask,
                ReadDocumentCommand.ExecutionTask, AcceptCommand.ExecutionTask);
            foreach (var command in new[] { LoadCommand, NextCommand, PreviousCommand, ReadDocumentCommand, AcceptCommand })
                await command.DisposeAsync();
            completion.TrySetResult();
        }
        catch (Exception error) { completion.TrySetException(error); }
    }
}
