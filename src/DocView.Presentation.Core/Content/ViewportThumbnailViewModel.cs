using System.ComponentModel;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>One visible page's thumbnail state; created only when the viewport requests it.</summary>
public sealed class PageThumbnail : INotifyPropertyChanged
{
    /// <summary>Zero-based document page; never an image/document identity.</summary>
    public int PageIndex { get; }
    /// <summary>One-based page label for a virtualized View.</summary>
    public int PageNumber => PageIndex + 1;
    /// <summary>Borrowed immutable cache frame, or null while pending/offscreen/unavailable.</summary>
    public PageFrame? Frame { get; private set; }
    internal int ViewQuarterTurns { get; set; }
    /// <summary>Safe page-level error; no filenames or provider exception text.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Accessible state for the realized thumbnail; loading is distinct from a decoded page or failure.</summary>
    public string AccessibleDescription => Frame is not null ? $"Миниатюра страницы {PageNumber} загружена" :
        Error.Length > 0 ? Error : $"Миниатюра страницы {PageNumber} загружается";
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal PageThumbnail(int pageIndex) { PageIndex = pageIndex; }
    internal void Apply(PageFrame? frame, string error = "")
    { if (ReferenceEquals(Frame, frame) && Error == error) return; Frame = frame; Error = error; PropertyChanged?.Invoke(this, new(nameof(Frame))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(AccessibleDescription))); }
}

/// <summary>Window-owned serialized viewport work: visible pages first, bounded optional prefetch and managed-pixel cache.</summary>
/// <remarks>The View calls/awaits SetViewportAsync on its presentation context. One incremental consumer retains
/// overlapping work and cancels obsolete sources/pages; at most128 visible and two prefetch pages are requested.
/// It does not queue every document page or create a polling timer. A selected-image load prepares authority,
/// revision/copies once; sparse rotation batches precede base-only decoding. Cache hits do no database work.
/// Retained ready rows do no IO on geometry changes; content/revocation notifications Clear them.
/// One owned pump loads sequentially and only cancels an in-flight page removed from visible/prefetch demand.
/// Image-wide integrity failures clear pixels and remain settled until source change/explicit refresh. Page-local
/// failures keep healthy frames; transient failures can retry on new demand after a10-second monotonic cooldown.</remarks>
public sealed class ViewportThumbnailViewModel(DocumentContentCatalog content, ILogger? logger = null, TimeProvider? timeProvider = null, CancellationToken ownerLifetime = default) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly ILogger diagnostics = logger ?? content.ThumbnailDiagnostics;
    private sealed record Failure(string Message, string Classification, bool Terminal, long At);
    private sealed class RotationBatchFailure(Exception inner, int[] pages) : Exception("Thumbnail rotation batch failed.", inner)
    { internal int[] Pages { get; } = pages; }
    private readonly Dictionary<int, Failure> failures = [];
    private Failure? imageFailure;
    private sealed record SourceKey(DocumentReadContext Context, DocumentImageMetadata Image, int Rotation);
    private SourceKey? source;
    private ThumbnailImageLoad? loadedImage;
    private Task<ThumbnailImageLoad>? imagePreparation;
    private bool awaitingAdmittedImage;
    private bool requiresOwnedAdmission;
    private sealed class ImageAdmissionRetired : OperationCanceledException { }
    private long imageGeneration;
    /// <summary>Prepares the source at selection time, independently of the number of visible thumbnails.</summary>
    public async Task PrepareImageAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        => _ = await PrepareImageLoadAsync(context, image, token);
    /// <summary>Whether this exact image source was already prepared; long-lived knowledge is only for base thumbnails.</summary>
    public bool HasPreparedImage(DocumentReadContext context, DocumentImageMetadata image) =>
        source?.Context == context && source.Image == image && loadedImage is { IsCurrent: true };
    /// <summary>Returns the selected image load; initial full-page reuse requires its original request token.</summary>
    public Task<ThumbnailImageLoad> PrepareImageLoadAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        => PrepareImageLoadAsync(context, image, token, allowSourceAdmission: true);
    /// <summary>Page navigation may borrow current/pending admitted RAM only; explicit source selection permits fresh admission.</summary>
    public async Task<ThumbnailImageLoad> PrepareImageLoadAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token,
        bool allowSourceAdmission)
    {
        ObjectDisposedException.ThrowIf(closed, this); ownerLifetime.ThrowIfCancellationRequested();
        if (source?.Context != context || source.Image != image)
        {
            Clear(waitForOwnedAdmission: requiresOwnedAdmission || !allowSourceAdmission);
            source = new(context, image, 0); sourceIdentity = Guid.NewGuid();
        }
        return await EnsureImageAsync(context, image, token, allowReadmission: allowSourceAdmission, allowInitialAdmission: allowSourceAdmission);
    }
    private async Task<ThumbnailImageLoad> EnsureImageAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token,
        bool allowReadmission = false, bool allowInitialAdmission = true)
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Thumbnails");
        token.ThrowIfCancellationRequested();
        RetireInvalidatedImage();
        if (loadedImage is { } existing) return existing;
        if (content.TryGetCurrentThumbnailImage(context, image, out var admitted))
        { loadedImage = admitted!; awaitingAdmittedImage = requiresOwnedAdmission = false; ImageLoadCount++; return admitted!; }
        if (imagePreparation is null && content.TryGetCurrentThumbnailPreparation(context, image, out var existingAdmission))
            imagePreparation = existingAdmission!.WaitAsync(sourceLifetime.Token);
        // A viewport is not a fresh read capability. After another view retires our generation,
        // only an owned image refresh may admit its replacement; do not turn layout/page demand into SQL.
        if (imagePreparation is null && (((awaitingAdmittedImage || requiresOwnedAdmission) && !allowReadmission) || !allowInitialAdmission))
            throw new ImageAdmissionRetired();
        long epoch = imageGeneration;
        // Shared preparation belongs to the source, while each caller owns only its cancellable wait.
        var pending = imagePreparation ??= content.PrepareThumbnailsAsync(context, image, sourceLifetime.Token);
        try
        {
            var prepared = await pending.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            if (closed || epoch != imageGeneration) throw new ImageAdmissionRetired();
            if (!prepared.IsCurrent)
            {
                if (ReferenceEquals(imagePreparation, pending)) imagePreparation = null;
                awaitingAdmittedImage = true; throw new ImageAdmissionRetired();
            }
            if (loadedImage is null) { loadedImage = prepared; awaitingAdmittedImage = requiresOwnedAdmission = false; ImageLoadCount++; }
            return prepared;
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested && pending.IsCanceled)
        {
            if (epoch == imageGeneration && ReferenceEquals(imagePreparation, pending))
            { imagePreparation = null; awaitingAdmittedImage = true; }
            throw new ImageAdmissionRetired();
        }
        catch { if ((pending.IsCanceled || pending.IsFaulted) && ReferenceEquals(imagePreparation, pending)) imagePreparation = null; throw; }
    }

    private void RetireInvalidatedImage()
    {
        if (loadedImage is not { IsCurrent: false }) return;
        loadedImage = null; imagePreparation = null; awaitingAdmittedImage = true; imageGeneration++; generation++;
        cache.Clear(); prefetched.Clear(); failures.Clear(); imageFailure = null; error = "";
        foreach (var row in visible) row.Apply(null);
        currentRead?.Cancel();
    }
    /// <summary>Actual prepared source loads, independent of visible page count.</summary>
    public long ImageLoadCount { get; private set; }
    /// <summary>Actual base decodes; cache hits and unchanged layouts do not increment this.</summary>
    public long DecodeCount { get; private set; }
    /// <summary>Ready cached frames restored synchronously before viewport notifications, without IO.</summary>
    public long WarmRestoreCount { get; private set; }
    private Guid sourceIdentity;
    private long suppressed;
    /// <summary>Admission counter; suppressed geometry demands do not read metadata or decode.</summary>
    public long RetrySuppressedCount => suppressed;
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource sourceLifetime = new();
    private CancellationTokenSource ReplaceSourceLifetime()
    {
        var previous = sourceLifetime; sourceLifetime = new(); return previous;
    }
    private CancellationTokenSource? currentRead;
    private int currentPage = -1;
    private Task pump = Task.CompletedTask;
    private Demand? demand;
    private TaskCompletionSource? completion;
    private readonly HashSet<int> prefetched = [];
    private sealed record Demand(DocumentReadContext Context, DocumentImageMetadata Image, int Rotation, int[] Ahead, CancellationToken Token,
        IReadOnlyDictionary<int,int> PageRotations)
    { internal int RotationFor(int page) => PageRotations.GetValueOrDefault(page, Rotation); }
    private readonly DocumentRenditionCache cache = new(ThumbnailProfile.CacheBytes, ThumbnailProfile.CacheEntries);
    private IReadOnlyList<PageThumbnail> visible = [];
    private long generation;
    private bool closed, busy;
    private string error = "";
    /// <summary>Current viewport only, in caller order; offscreen frames lose their display references.</summary>
    public IReadOnlyList<PageThumbnail> Visible => visible;
    /// <summary>Current bounded request generation is still loading.</summary>
    public bool IsBusy => busy;
    /// <summary>Safe authority/revision error for the current generation.</summary>
    public string Error => error;
    /// <summary>Byte-accounted cache size for performance validation.</summary>
    public long CachedBytes => cache.Bytes;
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Loads requested visible pages sequentially and optional prefetch afterwards; a new viewport cancels obsolete work.</summary>
    public Task SetViewportAsync(DocumentReadContext context, DocumentImageMetadata image, IReadOnlyList<int> pages,
        int viewQuarterTurns = 0, IReadOnlyList<int>? prefetch = null, CancellationToken token = default, bool forceRefresh = false,
        IReadOnlyDictionary<int,int>? pageViewRotations = null)
    {
        ObjectDisposedException.ThrowIf(closed, this); ownerLifetime.ThrowIfCancellationRequested();
        RetireInvalidatedImage();
        int displayPages = content.DisplayPageCount(context, image);
        if (pages.Count > 128 || pages.Any(x => x < 0 || displayPages > 0 && x >= displayPages) || pages.Distinct().Count() != pages.Count
            || viewQuarterTurns is < 0 or > 3 || prefetch?.Count > 2 || prefetch?.Any(x => x < 0 || displayPages > 0 && x >= displayPages) == true)
            throw new ArgumentException("Invalid thumbnail viewport.");
        token.ThrowIfCancellationRequested();
        var offsets = pages.Concat(prefetch ?? []).Distinct().ToDictionary(page => page,
            page => pageViewRotations?.GetValueOrDefault(page, viewQuarterTurns) ?? viewQuarterTurns);
        if (offsets.Values.Any(value => value is < 0 or > 3)) throw new ArgumentException("Invalid page rotation.");
        var nextSource = new SourceKey(context, image, viewQuarterTurns);
        CancellationTokenSource? retiredSource = null;
        if (source?.Context != context || source.Image != image || forceRefresh) { retiredSource = ReplaceSourceLifetime(); loadedImage = null; imagePreparation = null; awaitingAdmittedImage = false; imageGeneration++; }
        bool sameSource = source == nextSource; source = nextSource;
        if (!sameSource || forceRefresh) sourceIdentity = Guid.NewGuid();
        var supersededRead = currentRead;
        bool cancelRead = !sameSource || forceRefresh;
        if (cancelRead) { generation++; foreach (var row in visible) row.Apply(null); cache.Clear(); prefetched.Clear(); failures.Clear(); imageFailure = null; error = ""; }
        if (imageFailure is { } whole && CanRetry(whole)) { imageFailure = null; error = ""; }
        var retained = sameSource ? visible.ToDictionary(row => row.PageIndex) : [];
        var next = pages.Select(index => retained.GetValueOrDefault(index) ?? new PageThumbnail(index)).ToArray();
        foreach (var row in visible.Except(next)) row.Apply(null);
        var ahead = (prefetch ?? []).Except(pages).Distinct().ToArray();
        var previousDemand = demand;
        demand = new(context, image, viewQuarterTurns, ahead, token, offsets);
        cancelRead |= currentPage >= 0 && !pages.Contains(currentPage) && !ahead.Contains(currentPage);
        cancelRead |= currentPage >= 0 && previousDemand is not null && previousDemand.RotationFor(currentPage) != demand.RotationFor(currentPage);
        foreach (int page in offsets.Keys.Where(page => previousDemand is not null && previousDemand.RotationFor(page) != offsets[page]))
            prefetched.Remove(page);
        completion?.TrySetResult(); completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var requested = completion; visible = next;
        foreach (var row in next)
        {
            int offset = offsets[row.PageIndex];
            if (row.ViewQuarterTurns != offset)
            {
                if (row.Frame is { } ready && loadedImage is { } prepared && prepared.TryRotation(row.PageIndex, out int stored))
                {
                    var key = new DocumentRenditionKey(context,image,row.PageIndex,ThumbnailProfile.Width,ThumbnailProfile.Height,(stored+offset)%4,DocumentRenderPurpose.Thumbnail);
                    // A stored-orientation row is a canonical source even after LRU eviction.
                    // A derived row may already have been downsampled: never rotate it again.
                    if (row.ViewQuarterTurns == 0) cache.Put(key with { QuarterTurns = stored }, ready);
                    row.Apply(TryCachedFrame(key,stored,out var rotated) ? rotated : null);
                }
                else row.Apply(null);
            }
            row.ViewQuarterTurns = offset;
        }
        foreach (var row in next.Where(row => row.Frame is null))
        {
            if (failures.TryGetValue(row.PageIndex, out var prior) && CanRetry(prior)) { failures.Remove(row.PageIndex); prior = null; }
            var blocked = imageFailure ?? prior;
            if (blocked is null && loadedImage is { } prepared && prepared.TryRotation(row.PageIndex, out int stored) &&
                TryCachedFrame(new(context, image, row.PageIndex, ThumbnailProfile.Width, ThumbnailProfile.Height, (row.ViewQuarterTurns + stored) % 4, DocumentRenderPurpose.Thumbnail), stored, out var warm))
            { row.Apply(warm); WarmRestoreCount++; }
            else row.Apply(null, blocked?.Message ?? "");
            if (blocked is not null) suppressed++;
        }
        try { diagnostics.LogDebug(new EventId(2155, "ThumbnailRetryAdmission"),
            "Thumbnail admission image {ImageId}, context {ContextKind}, source {SourceIdentity}, bytes {ExpectedBytes}, pages {ExpectedPages}, modified {SourceRevision}, purpose {Purpose}, generation {Generation}, visible {VisiblePages}, decision {RetryDecision}, failure {FailureClassification}, suppressed {SuppressedCount}",
            image.ImageId, context.GetType().Name, sourceIdentity, image.Bytes, image.Pages, image.ModifiedAt, "Thumbnail", generation,
            string.Join(',', pages), imageFailure is null && next.Any(row => row.Error.Length == 0 && row.Frame is null) ? "LoadMissing" : "RetainOrSuppress", imageFailure?.Classification ?? failures.Values.FirstOrDefault()?.Classification ?? "None", suppressed); } catch { }
        // Cancel may resume the pump inline: publish the entire new demand first.
        if (retiredSource is not null)
        {
            // Cancellation can resume the pump inline. All new source/demand state is
            // already published, and the old read is linked to this retired authority.
            retiredSource.Cancel(); retiredSource.Dispose();
        }
        else if (cancelRead) supersededRead?.Cancel();
        Changed();
        if (!busy) { busy = true; pump = PumpAsync(); }
        return AwaitDemandAsync(requested, token);
    }

    private async Task AwaitDemandAsync(TaskCompletionSource requested, CancellationToken token)
    {
        using var registration = token.Register(() =>
        {
            // Superseded callers no longer own a retained in-flight page.
            if (ReferenceEquals(completion, requested)) { try { currentRead?.Cancel(); } catch (ObjectDisposedException) { } }
            requested.TrySetCanceled(token);
        });
        await requested.Task;
    }
    private async Task PumpAsync()
    {
        using var panelRoute = DatabaseActivity.RoutePanel(this, "Thumbnails");
        try
        {
            while (!closed && demand is { } captured)
            {
                if (ownerLifetime.IsCancellationRequested || lifetime.IsCancellationRequested)
                { completion?.TrySetCanceled(ownerLifetime.IsCancellationRequested ? ownerLifetime : lifetime.Token); break; }
                if (captured.Token.IsCancellationRequested) { completion?.TrySetCanceled(captured.Token); break; }
                var row = visible.FirstOrDefault(row => row.Frame is null && row.Error.Length == 0);
                int page = row?.PageIndex ?? (imageFailure is not null ? -1 : captured.Ahead.FirstOrDefault(index => !prefetched.Contains(index) && !failures.ContainsKey(index), -1));
                if (page < 0) { completion?.TrySetResult(); break; }
                long sourceGeneration = generation;
                using var reading = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, ownerLifetime, sourceLifetime.Token);
                currentRead = reading; currentPage = page;
                ThumbnailImageLoad? readingImage = null;
                try
                {
                    var prepared = loadedImage;
                    if (prepared is null)
                    {
                        prepared = await EnsureImageAsync(captured.Context, captured.Image, reading.Token);
                        reading.Token.ThrowIfCancellationRequested();
                        if (sourceGeneration != generation) continue;
                    }
                    readingImage = prepared;
                    var group = visible.Where(value => value.Frame is null && value.Error.Length == 0).Select(value => value.PageIndex).Concat(captured.Ahead).Distinct().ToArray();
                    try { await content.PrepareThumbnailRotationsAsync(prepared, group, reading.Token); }
                    catch (Exception failure) when (failure is not OperationCanceledException) { throw new RotationBatchFailure(failure, group); }
                    reading.Token.ThrowIfCancellationRequested();
                    int rotation = captured.RotationFor(page);
                    var frame = await Load(captured.Context, captured.Image, page, rotation, reading.Token);
                    if (!closed && sourceGeneration == generation && !reading.IsCancellationRequested && demand?.RotationFor(page) == rotation)
                    {
                        prefetched.Add(page);
                        visible.FirstOrDefault(value => value.PageIndex == page)?.Apply(frame);
                    }
                }
                catch (OperationCanceledException) when (reading.IsCancellationRequested)
                {
                    if (ownerLifetime.IsCancellationRequested || lifetime.IsCancellationRequested)
                    { completion?.TrySetCanceled(ownerLifetime.IsCancellationRequested ? ownerLifetime : lifetime.Token); break; }
                }
                catch (ImageAdmissionRetired)
                {
                    if (sourceGeneration != generation) continue;
                    completion?.TrySetResult(); break;
                }
                catch (OperationCanceledException) when (readingImage is { IsCurrent: false } || awaitingAdmittedImage)
                {
                    RetireInvalidatedImage();
                    if (content.TryGetCurrentThumbnailImage(captured.Context, captured.Image, out var admitted))
                    { loadedImage = admitted!; awaitingAdmittedImage = requiresOwnedAdmission = false; ImageLoadCount++; continue; }
                    // Superseded shared authority is not a page failure. Remain empty until a current
                    // admitted source is available; never spin or initiate IO from this viewport.
                    completion?.TrySetResult(); break;
                }
                catch (Exception failure)
                {
                    if (sourceGeneration == generation)
                    {
                        error = failure is DocumentContentException or PreviewException or ThumbnailRenderException ? failure.Message : "Не удалось загрузить миниатюры. Обновите документ.";
                        bool terminal = failure is ThumbnailRenderException { Code: "IntegrityViolation" or "UnsupportedContent" or "Unsupported" or "PageRange" or "AccessDenied" };
                        bool wholeImage = failure is DocumentContentException || failure is ThumbnailRenderException { Code: "IntegrityViolation" or "AccessDenied" };
                        var admitted = new Failure(error, failure is ThumbnailRenderException refusal ? refusal.Code + "/" + refusal.Diagnostic?.Reason : failure.GetType().Name, terminal, clock.GetTimestamp());
                        if (wholeImage) { imageFailure = admitted; cache.Clear(); foreach (var value in visible) value.Apply(null, error); }
                        else
                        {
                            foreach (var failedPage in failure is RotationBatchFailure batch ? batch.Pages : [page])
                            {
                                if (failures.Count >= 256 && !failures.ContainsKey(failedPage)) failures.Remove(failures.Keys.First());
                                failures[failedPage] = admitted; visible.FirstOrDefault(value => value.PageIndex == failedPage)?.Apply(null, error);
                            }
                        }
                        try { diagnostics.LogWarning(new EventId(2156, "ThumbnailFailureAdmission"), "Thumbnail failure image {ImageId}, page {PageIndex}, generation {Generation}, class {FailureClassification}, scope {FailureScope}, retry {RetryDecision}", captured.Image.ImageId, page, generation, admitted.Classification, wholeImage ? "Image" : "Page", terminal ? "ExplicitRefreshOrSourceChange" : "DemandAfterCooldown"); } catch { }
                        if (wholeImage) { completion?.TrySetResult(); break; }
                    }
                }
                finally { if (ReferenceEquals(currentRead, reading)) { currentRead = null; currentPage = -1; } }
            }
        }
        finally { busy = false; Changed(); }
    }
    private bool CanRetry(Failure failure) => !failure.Terminal && clock.GetElapsedTime(failure.At) >= TimeSpan.FromSeconds(10);

    private async Task<PageFrame> Load(DocumentReadContext context, DocumentImageMetadata image, int page, int rotation,
        CancellationToken caller, bool visiblePage = true)
    {
        using var limit = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var authority = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, ownerLifetime, sourceLifetime.Token, limit.Token);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller, authority.Token);
        var token = linked.Token;
        var prepared = loadedImage ?? throw new InvalidOperationException("Image source was not prepared.");
        token.ThrowIfCancellationRequested(); var key = new DocumentRenditionKey(context, image, page, ThumbnailProfile.Width, ThumbnailProfile.Height, (rotation + prepared.Rotation(page)) % 4, DocumentRenderPurpose.Thumbnail);
        if (!TryCachedFrame(key, prepared.Rotation(page), out var frame))
        {
            DecodeCount++;
            // Keep only the stored-orientation source in the existing bounded LRU. Derived
            // view pixels belong to the row, so repeated turns cannot accumulate resampling.
            var canonical = await content.RenderBackgroundThumbnailAsync(prepared, page, 0, caller, authority.Token);
            token.ThrowIfCancellationRequested();
            cache.Put(key with { QuarterTurns = prepared.Rotation(page) }, canonical);
            frame = rotation == 0 ? canonical : ThumbnailRasterRotation60.Rotate(canonical, rotation);
            if (rotation != 0) RasterRotationCount++;
        }
        // The cache holds only file pixels: signatures/artwork can change without a new image revision.
        return frame!;
    }
    /// <summary>Updates one current image's page intent without retiring other rows or their cache entries.</summary>
    public Task SetPageRotationAsync(DocumentReadContext context, DocumentImageMetadata image, int page, int rotation)
    {
        if (closed || source?.Context != context || source.Image != image || demand is not { } current) return Task.CompletedTask;
        var offsets = current.PageRotations.ToDictionary(pair => pair.Key, pair => pair.Value);
        offsets[page] = rotation;
        return SetViewportAsync(context, image, visible.Select(row => row.PageIndex).ToArray(), current.Rotation,
            current.Ahead, current.Token, pageViewRotations: offsets);
    }
    public long RasterRotationCount { get; private set; }
    private bool TryCachedFrame(DocumentRenditionKey key, int stored, out PageFrame? frame)
    {
        if (cache.TryGet(key with { QuarterTurns = stored }, out var canonical))
        {
            int turns = (key.QuarterTurns - stored + 4) % 4;
            frame = turns == 0 ? canonical : ThumbnailRasterRotation60.Rotate(canonical!, turns);
            if (turns != 0) RasterRotationCount++;
            return true;
        }
        frame = null;
        return false;
    }
    /// <summary>Preempts pending decode/prefetch while retaining already authorized visible/cache frames.</summary>
    public void CancelPending() { generation++; demand = null; completion?.TrySetResult(); currentRead?.Cancel(); }
    /// <summary>Clears old authority's display/cache immediately, before any new selection can complete.</summary>
    public void Clear() => Clear(waitForOwnedAdmission: false);
    /// <summary>Confirmed mutation can require an owned refresh before any viewport may create another source load.</summary>
    public void Clear(bool waitForOwnedAdmission)
    {
        var retiredSource = ReplaceSourceLifetime();
        generation++; demand = null; completion?.TrySetResult();
        foreach (var row in visible) row.Apply(null);
        visible = []; cache.Clear(); prefetched.Clear(); failures.Clear(); imageFailure = null;
        source = null; loadedImage = null; imagePreparation = null; awaitingAdmittedImage = false;
        requiresOwnedAdmission = waitForOwnedAdmission; imageGeneration++; error = "";
        retiredSource.Cancel(); retiredSource.Dispose(); Changed();
    }
    /// <summary>Cancels and observes every owned operation before releasing cached pixels.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; Clear(); await lifetime.CancelAsync(); try { await pump; } finally { sourceLifetime.Dispose(); lifetime.Dispose(); } }
    private void Changed() { PropertyChanged?.Invoke(this, new(nameof(Visible))); PropertyChanged?.Invoke(this, new(nameof(IsBusy))); PropertyChanged?.Invoke(this, new(nameof(Error))); PropertyChanged?.Invoke(this, new(nameof(CachedBytes))); }
}
