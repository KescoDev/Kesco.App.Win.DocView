using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Portable legacy stamp chooser state: metadata list, required approvals and one lazy selected-image preview.</summary>
/// <remarks>The owning view activates LoadCommand and awaits SelectAsync on its serialized presentation context.
/// Selection replacement cancels/retires old results. Parent invalidates on source/authority change and awaits
/// disposal before releasing dependencies. Accept yields only a placement draft; signing/force-save remain
/// separate workflows. No WPF, global cache, polling timer or eager bitmap collection.</remarks>
public sealed class DocumentStampChoiceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentSignatureSnapshot baseline;
    private readonly DocumentStampCatalogService catalog;
    private readonly DocumentStampPlacementService placement;
    private readonly ILogger logger;
    private readonly LatestOperation preview = new();
    private readonly CancellationTokenSource lifetime = new();
    private DocumentStampChoiceReview? review;
    private DocumentStampPlacementDraft? prepared;
    private bool stopping, invalidated, loadingPreview;
    private long generation;
    private Task? disposal;

    /// <summary>Metadata-only rows including currently disabled choices; personal captions never enter logs.</summary>
    public IReadOnlyList<DocumentStampDefinition> Definitions { get; private set; } = [];
    /// <summary>Selected metadata identity; does not imply that its appearance is ready or placement is permitted.</summary>
    public int? SelectedId { get; private set; }
    /// <summary>Only the current chosen appearance; the view borrows immutable pixels and releases old references on notification.</summary>
    public StampBitmap? Preview => prepared?.Bitmap;
    /// <summary>Current selection decode is pending; acceptance stays disabled through completion.</summary>
    public bool IsLoadingPreview => loadingPreview;
    /// <summary>List activation/reload is running; selection cannot use a partially replaced review.</summary>
    public bool IsLoadingDefinitions => LoadCommand.IsRunning;
    /// <summary>Display-only original approval requirement for a disabled choice, never diagnostic data.</summary>
    public string RequiredSignatures { get; private set; } = "";
    /// <summary>Safe loading/capability failure or empty-list explanation for the chooser.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Only explicit acceptance produces a result; it is not a signature or save receipt.</summary>
    public DocumentStampPlacementDraft? Result { get; private set; }
    /// <summary>Explicit cancellation or disposal without an accepted choice; never a placement result.</summary>
    public bool IsCancelled { get; private set; }
    /// <summary>Loads only definition metadata on explicit dialog activation or reload.</summary>
    public AsyncUiCommand LoadCommand { get; }
    /// <summary>Transfers the current prepared draft to the parent placement flow, with no database write.</summary>
    public AsyncUiCommand AcceptCommand { get; }
    /// <summary>Cancels pending reads/preview and resolves the chooser without a selected draft.</summary>
    public AsyncUiCommand CancelCommand { get; }
    /// <inheritdoc/>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Captures the parent's current real-image signing review without starting I/O or decoding every definition.</summary>
    public DocumentStampChoiceViewModel(DocumentSignatureSnapshot baseline, DocumentStampCatalogService catalog,
        DocumentStampPlacementService placement, ILogger<DocumentStampChoiceViewModel> logger)
    {
        this.baseline = baseline ?? throw new ArgumentNullException(nameof(baseline));
        this.catalog = catalog; this.placement = placement; this.logger = logger;
        if (!baseline.CanAdd(DocumentSignatureKind.Stamp)) throw new ArgumentException("Stamp choice is unavailable.", nameof(baseline));
        LoadCommand = new((_, token) => LoadAsync(token), logger, _ => Active);
        AcceptCommand = new((_, _) =>
        {
            Result = prepared; Changed(); return Task.CompletedTask;
        }, logger, _ => Active && !LoadCommand.IsRunning && !loadingPreview && prepared is not null && prepared.Definition?.Id == SelectedId);
        CancelCommand = new((_, _) =>
        {
            IsCancelled = true; lifetime.Cancel(); ResetSelection(); Definitions = []; review = null; Changed(); return Task.CompletedTask;
        }, logger, _ => !stopping && Result is null && !IsCancelled);
        LoadCommand.PropertyChanged += LoadingChanged;
    }

    /// <summary>Replaces the preview only; disabled rows show their required approvals without requesting bytes.</summary>
    public Task SelectAsync(int? stampId, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (!Active || LoadCommand.IsRunning || review is null) return Task.CompletedTask;
        var selected = stampId is null ? null : Definitions.SingleOrDefault(x => x.Id == stampId);
        if (stampId is not null && selected is null) throw new ArgumentException("Unknown stamp selection.", nameof(stampId));
        ResetSelection(); SelectedId = stampId; RequiredSignatures = selected?.RequiredSignatures ?? ""; Status = "";
        long captured = generation; var capturedReview = review;
        if (selected?.CanPlace != true)
        {
            if (selected is not null) Status = "Для этого штампа не выполнены требования к подписям или правам.";
            Changed(); return Task.CompletedTask;
        }
        bool Current() => Active && captured == generation && SelectedId == selected.Id;
        return preview.RunAsync(ct => placement.PrepareAsync(capturedReview, selected.Id, ct), result =>
        {
            if (!Current()) return;
            if (result.Outcome == DocumentStampReviewOutcome.Available && result.Draft is { } draft && draft.Definition?.Id == selected.Id)
                prepared = draft;
            else
            {
                prepared = null; Status = result.Outcome == DocumentStampReviewOutcome.Denied
                    ? "Право на постановку штампа больше недоступно. Обновите документ."
                    : "Документ или определение штампа изменились. Обновите документ.";
            }
            Changed();
        }, error =>
        {
            if (!Current()) return;
            logger.LogWarning("Selected stamp preview failed with {ExceptionType}", error.GetType().Name);
            prepared = null; Status = "Не удалось подготовить выбранный штамп."; Changed();
        }, busy => { if (Current()) { loadingPreview = busy; Changed(); } }, token);
    }

    /// <summary>Parent retires this captured scope on any content/authority transition; the same chooser cannot silently retarget.</summary>
    public void Invalidate()
    {
        if (stopping) return;
        invalidated = true; lifetime.Cancel(); ResetSelection(); Definitions = []; review = null; Result = null;
        Status = "Документ изменился. Закройте выбор штампа и откройте его заново."; Changed();
    }

    private bool Active => !stopping && !invalidated && !IsCancelled && Result is null;
    private async Task LoadAsync(CancellationToken token)
    {
        using var loadCancellation = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        var linkedToken = loadCancellation.Token;
        ResetSelection(); Definitions = []; review = null; Status = ""; Changed();
        try
        {
            var result = await catalog.ReadAsync(baseline, linkedToken);
            linkedToken.ThrowIfCancellationRequested();
            if (!Active) return;
            if (result.Outcome == DocumentStampReviewOutcome.Available && result.Review is { } current)
            {
                review = current; Definitions = current.Definitions;
                if (Definitions.Count == 0) Status = "Для этого изображения нет доступных определений штампов.";
            }
            else Status = "Документ или права изменились. Откройте выбор штампа заново.";
        }
        catch (OperationCanceledException) when (linkedToken.IsCancellationRequested) { }
        catch (Exception error)
        {
            logger.LogWarning("Stamp chooser loading failed with {ExceptionType}", error.GetType().Name);
            if (Active) Status = "Не удалось загрузить список штампов.";
        }
        finally { Changed(); }
    }
    private void ResetSelection()
    { generation++; preview.Cancel(); prepared = null; SelectedId = null; loadingPreview = false; RequiredSignatures = ""; }
    private void LoadingChanged(object? sender, PropertyChangedEventArgs args) => Changed();
    private void Changed()
    {
        if (stopping) return;
        AcceptCommand.NotifyCanExecuteChanged(); CancelCommand.NotifyCanExecuteChanged(); LoadCommand.NotifyCanExecuteChanged();
        PropertyChanged?.Invoke(this, new(null));
    }
    /// <summary>Cancels/drains command and latest-preview ownership before the dialog releases its data and subscriptions.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= StopAsync());
    private async Task StopAsync()
    {
        stopping = true; lifetime.Cancel(); ResetSelection(); LoadCommand.PropertyChanged -= LoadingChanged;
        await LoadCommand.DisposeAsync(); await AcceptCommand.DisposeAsync(); await CancelCommand.DisposeAsync(); await preview.DisposeAsync();
        // Accepted draft ownership transfers to the parent; closing the chooser must not erase its result.
        if (Result is null) IsCancelled = true;
        Definitions = []; review = null; prepared = null; PropertyChanged = null; lifetime.Dispose();
    }
}
