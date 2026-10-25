using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Core;

/// <summary>Portable MVVM preview: current page, commands, view rotation, resolution and cancellable loading.</summary>
/// <remarks>Window-owned, called on the presentation context. Each action owns its returned Task; stale completions are rejected.</remarks>
public sealed partial class PreviewViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly DocumentPreview? preview;
    private readonly ILogger navigationLogger;
    private DocumentContentCatalog? content;
    private readonly DocumentSessionRegistry? sessions;
    /// <summary>Retains the established main-preview port for previously migrated source controllers.</summary>
    public PreviewViewModel(DocumentPreview preview, DocumentContentCatalog? content = null, ILogger? logger = null) : this(preview, content, null, logger) { }
    /// <summary>Uses the complete borrowed content catalog without inventing a main-image fallback.</summary>
    public PreviewViewModel(DocumentContentCatalog content, ILogger? logger = null) : this(null, content, null, logger) { }
    /// <summary>Owns one view lease from the composition's shared registry; other windows retain independent viewport state.</summary>
    public PreviewViewModel(DocumentSessionRegistry sessions, ILogger? logger = null) : this(null, null, sessions, logger) { }
    private PreviewViewModel(DocumentPreview? preview, DocumentContentCatalog? content, DocumentSessionRegistry? sessions, ILogger? logger)
    {
        if (preview is null && content is null && sessions is null) throw new ArgumentNullException(nameof(preview));
        this.preview = preview; this.content = content; this.sessions = sessions;
        navigationLogger = logger ?? NullLogger<PreviewViewModel>.Instance;
        releaseTask = ReleaseRetiredAsync();
        InitializeCommands(navigationLogger);
    }
    private readonly LatestOperation loading = new();
    private DocumentReadContext? folder;
    private int documentId, pageIndex, quarterTurns, resolution = 1600;
    // Preserve the user's latest requested viewport even when an external invalidation replaces an in-flight decode.
    private int requestedPage, requestedRotation, requestedResolution = 1600;
    private int? boundMainImageId;
    private long pageRequestGeneration;
    public int NavigationPageCount => Frame is { } current && renderedMetadata == SelectedImage ? current.PageCount : SelectedImage?.Pages ?? 0;
    private PageFrame? frame;
    private DocumentReadContext? renderedContext;
    private DocumentImageMetadata? renderedMetadata;
    private int renderedDocumentId;
    private bool busy;
    private string status = "Выберите документ с изображением.";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Current bounded BGRA buffer; presentation may copy it into a frozen BitmapSource.</summary>
    public PageFrame? Frame { get => frame; private set { if (!ReferenceEquals(frame, value)) InvalidatePreviewDetail(); Set(ref frame, value); } }
    /// <summary>True until the owned preview operation completes or observes cancellation.</summary>
    public bool IsBusy { get => busy; private set => Set(ref busy, value); }
    /// <summary>Current zero-based page, kept separate from any uncompleted navigation request.</summary>
    public int PageIndex { get => pageIndex; private set => Set(ref pageIndex, value); }
    /// <summary>Latest explicit navigation target; old retained pixels still belong to PageIndex until render commits.</summary>
    public int NavigationPageIndex => requestedPage;
    /// <summary>Page information, empty state or sanitized preview error.</summary>
    public string Status { get => status; private set => Set(ref status, value); }
    /// <summary>View-only rotation; never writes a stored rotation or modifies the document.</summary>
    public int QuarterTurns => quarterTurns;
    /// <summary>Requested maximum edge; zoom changes rendition resolution within the four-million-pixel budget.</summary>
    public int Resolution => resolution;

    /// <summary>Invalidates the previous preview immediately on document/folder changes.</summary>
    public void Clear() { if(folder is not null) preview?.InvalidateDisplay(folder,documentId); RememberVariantViewport(); variantTransition.Cancel(); CancelCopy(); contentLoading.Cancel(); loading.Cancel(); RetireCurrent(); ClearContent(); Set(ref mainImageContext, false, nameof(HasImageContext)); folder = null; documentId = 0; PageIndex = 0; Set(ref requestedPage, 0, nameof(NavigationPageIndex)); requestedRotation = quarterTurns = 0; requestedResolution = resolution = 1600; scroll = ViewportScrollPosition.Start; Frame = null; Status = "Выберите документ с изображением."; }
    /// <summary>Loads page one after metadata has established the current selection.</summary>
    public Task SelectDocumentAsync(WorkFolderKey key, DocumentDetails details)
        => SelectContextAsync(new WorkDocumentContext(key), details);

    /// <summary>Loads the shared catalog/work surface using an explicit provider-revalidated context.</summary>
    public Task SelectContextAsync(DocumentReadContext context, DocumentDetails details, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if(folder == context && documentId == details.DocumentId && boundMainImageId == details.MainImageId)
        {
            // A replacement controller refresh may have cancelled the initial rendition.
            // Resume from the prepared display session instead of leaving an empty window.
            if (Frame is null && HasImageContext)
                return LoadAsync(requestedPage, requestedRotation, requestedResolution, cancellationToken, preserveScroll: true);
            DocumentContentKey? pendingVariant = preferElectronicData && contentSnapshot?.HasElectronicData == true
                ? new(ContentVariantKind.ElectronicData, documentId) : contentSnapshot?.Select(null);
            if (SelectedVariant is null && pendingVariant is { } pending)
                return SelectVariantAsync(pending, cancellationToken);
            if (contentSnapshot is null && (content is not null || sessions is not null))
                return LoadContentAsync(SelectedVariant, cancellationToken);
            return Task.CompletedTask;
        }
        Clear(); folder = context; documentId = details.DocumentId; boundMainImageId = details.MainImageId;
        if (content is not null || sessions is not null) return LoadContentAsync(null, cancellationToken);
        if (details.MainImageId is null) { Status = "Основное изображение не назначено."; return Task.CompletedTask; }
        Set(ref mainImageContext, true, nameof(HasImageContext));
        return LoadAsync(0, 0, 1600, cancellationToken);
    }

    /// <summary>Reloads an externally changed image at the last requested viewport; the notification phase can cancel its owned preview slot.</summary>
    public Task RefreshCurrentAsync(WorkFolderKey key, DocumentDetails details, CancellationToken cancellationToken = default)
        => RefreshContextAsync(new WorkDocumentContext(key), details, cancellationToken);
    /// <summary>Reloads changed content under the same typed scope while retaining page/zoom/rotation; notifications own the phase token.</summary>
    public Task RefreshContextAsync(DocumentReadContext context, DocumentDetails details, CancellationToken cancellationToken = default)
    {
        if (folder != context || documentId != details.DocumentId) return Task.CompletedTask;
        boundMainImageId = details.MainImageId;
        content?.InvalidateDisplay(context,details.DocumentId,"ExplicitOrNotifiedRefresh");
        preview?.InvalidateDisplay(context,details.DocumentId);
        if (content is not null || sessions is not null) return LoadContentAsync(SelectedVariant, cancellationToken);
        foreach(var identity in pageRotations.Keys.Where(x=>x.Context==context && x.Document==details.DocumentId).ToArray()) pageRotations.Remove(identity);
        requestedRotation=0;
        if (details.MainImageId is null) { Clear(); return Task.CompletedTask; }
        Set(ref mainImageContext, true, nameof(HasImageContext));
        return LoadAsync(requestedPage, requestedRotation, requestedResolution, cancellationToken);
    }
    /// <summary>Moves one page only within the decoded document's known bounds.</summary>
    public Task ChangePageAsync(int delta) => !IsContentBusy && !IsTransitionBusy && NavigationPageCount > 0 &&
        (long)NavigationPageIndex + delta >= 0 && (long)NavigationPageIndex + delta < NavigationPageCount
        ? LoadAsync(NavigationPageIndex + delta, RotationForPage(NavigationPageIndex + delta), requestedResolution) : Task.CompletedTask;
    /// <summary>Jumps directly to a one-based page number, preserving the view settings; invalid input keeps the current frame.</summary>
    /// <remarks>Replaces the legacy page selector without constructing one UI element per page. Called by the toolbar and Enter key.</remarks>
    public Task GoToPageAsync(string number)
    {
        int pageCount = NavigationPageCount;
        if (IsContentBusy || IsTransitionBusy || pageCount == 0) return Task.CompletedTask;
        if (!int.TryParse(number, out int page) || page < 1 || page > pageCount)
        { Status = $"Введите номер страницы от 1 до {pageCount}."; return Task.CompletedTask; }
        if (page - 1 == NavigationPageIndex && (IsBusy || Frame is not null))
        { if (!IsBusy && Frame is { } ready) Status = $"Страница {page} из {ready.PageCount} · {ready.Width} × {ready.Height}"; return Task.CompletedTask; }
        return LoadAsync(page - 1, RotationForPage(page - 1), requestedResolution);
    }
    /// <summary>Opens the first or last page without decoding the intervening pages.</summary>
    public Task GoToBoundaryAsync(bool last) => NavigationPageCount > 0 ? GoToPageAsync((last ? NavigationPageCount : 1).ToString(System.Globalization.CultureInfo.InvariantCulture)) : Task.CompletedTask;
    /// <summary>Rotates the rendition clockwise without changing file data or database state.</summary>
    public Task RotateAsync() => RotateRequestedPageAsync(1);
    /// <summary>Changes rendition detail within explicit limits; UI scrolling exposes the larger page.</summary>
    public Task ZoomAsync(int delta) => ZoomDisplayAsync(delta);
    /// <summary>Cancels the decoder operation and clears its potentially outdated page.</summary>
    public void Cancel() { contentLoading.Cancel(); loading.Cancel(); Frame = null; Status = "Загрузка страницы отменена."; }
    /// <summary>Cancels and awaits owned requests before the renderer process is disposed.</summary>
    public async ValueTask DisposeAsync() { Clear(); await CloseDetailsAsync(); await CloseCommandsAsync(); await variantTransition.DisposeAsync(); await copyLoading.DisposeAsync(); await contentLoading.DisposeAsync(); await loading.DisposeAsync(); if(preview is not null) await preview.DrainInvalidatedAsync(); await CloseSessionsAsync(); viewports.Clear(); pageRotations.Clear(); }

    /// <summary>Clears old pixels before a cancellable request and publishes only a still-current completion on the presentation context.</summary>
    private Task LoadAsync(int page, int rotation, int detail, CancellationToken cancellationToken = default, bool preserveScroll = false, Action? onPublished = null, bool prepareImage = false)
    {
        if (!preserveScroll && page != PageIndex) scroll = ViewportScrollPosition.Start;
        if (folder is null) return Task.CompletedTask;
        long requestedAt = Stopwatch.GetTimestamp();
        long generation = ++pageRequestGeneration;
        bool changedPage = requestedPage != page;
        requestedPage = page;
        RememberPageRotation(page, rotation);
        requestedRotation = rotation; requestedResolution = detail;
        // The first busy notification must already carry the new target. Publishing
        // busy with the old target could itself reconcile selection back a page.
        IsBusy = true;
        if (changedPage) PropertyChanged?.Invoke(this, new(nameof(NavigationPageIndex)));
        var key = folder; int id = documentId;
        var selectedImage = selectedMetadata; var catalog = content; var resource = resources;
        navigationLogger.LogDebug("Page requested: generation {RequestGeneration}, requested page {RequestedPage}, committed page {CommittedPage}, image {ImageId}",generation,page,PageIndex,selectedImage?.ImageId);
        // Retain pixels only for navigation within the same authorized image. Source changes
        // clear them immediately; busy command guards prevent acting on the previous page.
        if (renderedContext != key || renderedDocumentId != id || renderedMetadata != selectedImage) Frame = null;
        else InvalidatePreviewDetail();
        Status = "Загрузка страницы…";
        navigationLogger.LogDebug("Page setup completed: generation {RequestGeneration}, page {PageIndex}, elapsed {SetupMs} ms",
            generation, page, Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds);
        return loading.RunAsync(async token =>
        {
            long providerAt = Stopwatch.GetTimestamp();
            navigationLogger.LogDebug("Page provider entered: generation {RequestGeneration}, page {PageIndex}, request elapsed {RequestElapsedMs} ms",
                generation, page, Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds);
            using var panelRoute = DocView.Application.DatabaseActivity.RoutePanel(this, "Content");
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, resource?.Lease.Lifetime ?? CancellationToken.None);
            try
            {
            for (int rangeAttempt = 0; ; rangeAttempt++)
            {
            try
            {
            if (catalog is not null && selectedImage is not null)
            {
                if(prepareImage) await catalog.PrepareThumbnailsAsync(key, selectedImage, linked.Token);
                if (thumbnails is { } lane)
                {
                    long prepareAt = Stopwatch.GetTimestamp();
                    bool initial = page == 0 && !lane.HasPreparedImage(key, selectedImage);
                    var prepared = await lane.PrepareImageLoadAsync(key, selectedImage, linked.Token, allowSourceAdmission: prepareImage);
                    navigationLogger.LogDebug("Page lane prepared: generation {RequestGeneration}, page {PageIndex}, elapsed {PrepareMs} ms",
                        generation, page, Stopwatch.GetElapsedTime(prepareAt).TotalMilliseconds);
                    if (initial) return await catalog.RenderPreparedInitialPageAsync(key, selectedImage, page, detail, detail, rotation, prepared, linked.Token);
                }
                return await catalog.RenderAsync(key, selectedImage, page, detail, detail, rotation, linked.Token);
            }
            if (preview is not null) return await preview.LoadInContextAsync(key, id, page, detail, detail, rotation, linked.Token);
            throw new DocumentContentException("Выберите доступный вариант изображения.");
            }
            catch (ArchivePageRangeCorrectionException corrected) when (rangeAttempt == 0 && page >= corrected.ActualPages)
            {
                linked.Token.ThrowIfCancellationRequested();
                // Retry through the catalog so rotation, overlays and cache keys use the actual page.
                page = corrected.ActualPages - 1;
                rotation = RotationForPage(page);
                requestedRotation = rotation;
                Set(ref requestedPage, page, nameof(NavigationPageIndex));
                navigationLogger.LogDebug("Page range corrected: generation {RequestGeneration}, page {PageIndex}, actual pages {ActualPages}", generation, page, corrected.ActualPages);
            }
            }
            }
            finally
            {
                navigationLogger.LogDebug("Page provider timing: generation {RequestGeneration}, page {PageIndex}, elapsed {ProviderMs} ms",
                    generation, page, Stopwatch.GetElapsedTime(providerAt).TotalMilliseconds);
                navigationLogger.LogDebug("Page provider completed: generation {RequestGeneration}, latest {LatestRequestGeneration}, completed page {CompletedPage}, requested page {RequestedPage}, disposition {CompletionDisposition}",
                    generation, pageRequestGeneration, page, requestedPage,
                    folder != key || documentId != id ? "SourceChanged" : generation != pageRequestGeneration ? "Superseded" : linked.IsCancellationRequested ? "Cancelled" : "Finished");
            }
        }, result =>
        {
            long applyAt = Stopwatch.GetTimestamp();
            navigationLogger.LogDebug("Page published: generation {RequestGeneration}, published page {PublishedPage}, requested page {RequestedPage}, image {ImageId}",generation,page,requestedPage,selectedImage?.ImageId);
            PageIndex = page; quarterTurns = rotation; resolution = detail;
            bool reusedFrame = result is not null && ReferenceEquals(Frame, result);
            renderedContext = key; renderedDocumentId = id; renderedMetadata = selectedImage; Frame = result;
            // A renderer may reuse its frame instance. Publish the newly committed page
            // even then, so page selectors observe coherent page/frame state.
            if (reusedFrame) PropertyChanged?.Invoke(this, new(nameof(Frame)));
            Status = result is null ? "Нет доступной локальной копии основного изображения." : $"Страница {page + 1} из {result.PageCount} · {result.Width} × {result.Height}";
            if (result is not null) onPublished?.Invoke();
            navigationLogger.LogDebug("Page UI applied: generation {RequestGeneration}, page {PageIndex}, apply {ApplyMs} ms, request elapsed {RequestElapsedMs} ms",
                generation, page, Stopwatch.GetElapsedTime(applyAt).TotalMilliseconds, Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds);
        }, error => { Frame = null; Status = error is PreviewException or DocumentContentException ? error.Message : "Не удалось загрузить изображение. Повторите выбор документа."; }, value =>
        {
            long busyAt = Stopwatch.GetTimestamp();
            IsBusy = value;
            navigationLogger.LogDebug("Page busy callback: generation {RequestGeneration}, page {PageIndex}, busy {Busy}, elapsed {BusyMs} ms, request elapsed {RequestElapsedMs} ms",
                generation, page, value, Stopwatch.GetElapsedTime(busyAt).TotalMilliseconds, Stopwatch.GetElapsedTime(requestedAt).TotalMilliseconds);
        }, cancellationToken);
    }
    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return; field = value; PropertyChanged?.Invoke(this, new(name)); }
}
