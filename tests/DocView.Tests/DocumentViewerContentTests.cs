using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>B10 read-only content/viewport contracts; stand adapters never replace real codec or production parity tests.</summary>
public sealed class DocumentViewerContentTests
{
    [Fact]
    public async Task SupersedingRefreshAfterCatalogAdoptionResumesVariantWithoutCatalogReload()
    {
        var fixture = new Fixture();
        await using var window = new DocumentWindowViewModel(Scope, 1, new PreviewViewModel(fixture.Catalog),
            (_, _, _) => Task.FromResult<DocumentDetails?>(Details()));
        Task? second = null;
        window.Preview.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(PreviewViewModel.IsContentBusy) && !window.Preview.IsContentBusy
                && window.Preview.Variants.Count > 0 && window.Preview.SelectedVariant is null && second is null)
            {
                second = window.RefreshAsync();
            }
        };
        await window.RefreshAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.NotNull(second);
        await second.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(window.CanOpenActions);
        Assert.NotNull(window.Preview.Frame);
        var control = new Fixture();
        await using var ordinary = new PreviewViewModel(control.Catalog);
        await ordinary.SelectContextAsync(Scope, Details());
        Assert.Equal(control.AuthorizationCalls, fixture.AuthorizationCalls);
        Assert.Single(fixture.Render.Requests);
    }

    [Fact]
    public async Task SupersedingInitialWindowRefreshResumesPreparedPageWithoutCatalogReload()
    {
        var fixture = new Fixture();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        fixture.Render.BeforeReturn = async token =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                entered.TrySetResult();
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
        };
        await using var window = new DocumentWindowViewModel(Scope, 1, new PreviewViewModel(fixture.Catalog),
            (_, _, _) => Task.FromResult<DocumentDetails?>(Details()));
        var first = window.RefreshAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        int reads = fixture.AuthorizationCalls;
        var second = window.RefreshAsync();
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(window.CanOpenActions);
        Assert.NotNull(window.Preview.Frame);
        Assert.False(window.Preview.IsBusy);
        Assert.Equal(2, calls);
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }

    [Fact]
    public async Task ToolbarNavigationRetainsFrameAndThumbnailDemandUntilNewPageIsReady()
    {
        var fixture = new Fixture(); await using var viewer = new PreviewViewModel(fixture.Catalog);
        await viewer.SelectContextAsync(Scope, Details()); await viewer.LoadThumbnailsAsync([0, 1, 2]);
        var displayed = viewer.Frame; var thumbnails = viewer.Thumbnails!.Visible.Select(row => row.Frame).ToArray();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Render.BeforeReturn = token => release.Task.WaitAsync(token);
        int calls = fixture.Render.Requests.Count;
        var next = viewer.NextCommand.ExecuteAsync();
        Assert.True(viewer.IsBusy); Assert.Same(displayed, viewer.Frame); Assert.False(viewer.IsImageReady);
        Assert.Equal(3, viewer.Thumbnails.Visible.Count); Assert.Equal(calls + 1, fixture.Render.Requests.Count);
        Assert.Same(next, viewer.NextCommand.ExecuteAsync()); Assert.Equal(calls + 1, fixture.Render.Requests.Count);
        release.TrySetResult(); await next.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, viewer.PageIndex); Assert.True(viewer.IsImageReady);
        Assert.True(thumbnails.Zip(viewer.Thumbnails.Visible).All(pair => ReferenceEquals(pair.First, pair.Second.Frame)));
        fixture.Render.BeforeReturn = _ => throw new IOException("Controlled full-page failure");
        await viewer.NextCommand.ExecuteAsync(); Assert.Null(viewer.Frame);
    }

    internal static readonly DocumentReadContext Scope = new WorkDocumentContext(new(1));
    internal static DocumentImageMetadata Image(int id = 10, int document = 1, int pages = 3, int? printed = null, int days = 0) =>
        new(id, document, new DateTime(2026, 10, 1).AddDays(days), 1, new DateTime(2026, 10, 1), 1, 1, new DateTime(2026, 10, 1), 1, "PDF", pages, 1000, printed, printed is null ? "" : "Printed");
    internal static DocumentDetails Details(int id = 1) => new(id, "Document", "Type", "1", null, "", 0, id * 10, default, default);
    internal sealed class Fixture
    {
        internal bool Authorized = true;
        internal int AuthorizationCalls;
        internal readonly SimulatedDocumentContent Store;
        internal readonly Renderer Render = new();
        internal readonly DocumentContentCatalog Catalog;
        internal Fixture()
        {
            Store = new((context, id, token) => { token.ThrowIfCancellationRequested(); AuthorizationCalls++; return Task.FromResult(Authorized); });
            Store.Set(new(1, 10, true, [Image(10), Image(11, days: -1), Image(12, printed: 3)]));
            Catalog = new(Store, Store, Render, NullLogger<DocumentContentCatalog>.Instance);
        }
    }
    internal sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        internal readonly List<(DocumentImage Image, int Page, int Rotation)> Requests = [];
        internal Func<CancellationToken, Task>? BeforeReturn;
        internal Func<Task>? OnDispose;
        internal int Disposals;
        public async Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
        {
            Requests.Add((image, pageIndex, quarterTurns)); if (BeforeReturn is not null) await BeforeReturn(token);
            return new(image.DeclaredPages, 1, 1, [0, 0, 0, 255], 0);
        }
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
            => (await RenderAsync(image, pageIndex, maxWidth, maxHeight, quarterTurns, token)) with { Purpose = PageRenderPurpose.Thumbnail };
        public async ValueTask DisposeAsync() { Disposals++; if (OnDispose is not null) await OnDispose(); }
    }
    [Fact]
    public async Task TransientThumbnailFailureRetriesOnlyNewDemandAfterCooldown()
    {
        var fixture = new Fixture(); var clock = new DatabaseAwareDeadlineTests.Clock();
        fixture.Render.BeforeReturn = _ => throw new IOException("Controlled sharing failure");
        await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog, timeProvider: clock);
        await thumbnails.SetViewportAsync(Scope, Image(), [0]); Assert.Equal(1, fixture.Render.Requests.Count);
        await thumbnails.SetViewportAsync(Scope, Image(), [0]); Assert.Equal(1, fixture.Render.Requests.Count);
        clock.Advance(11); Assert.Equal(1, fixture.Render.Requests.Count); // No automatic retry.
        fixture.Render.BeforeReturn = null; await thumbnails.SetViewportAsync(Scope, Image(), [0]);
        Assert.Equal(2, fixture.Render.Requests.Count); Assert.NotNull(Assert.Single(thumbnails.Visible).Frame);
    }

    [Fact]
    public async Task TerminalImageFailureCannotRetryFromAlternatingLayoutButRefreshCan()
    {
        var fixture = new Fixture();
        fixture.Render.BeforeReturn = _ => throw new ThumbnailRenderException("IntegrityViolation", new("SourceMetadata", "PageCountMismatch", Expected: 5, Actual: 4), "Controlled refusal");
        await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog);
        fixture.Store.Set(new(1, 10, false, [Image(pages: 5)]));
        await thumbnails.SetViewportAsync(Scope, Image(pages: 5), [0, 1, 2, 3, 4]);
        int renders = fixture.Render.Requests.Count, reads = fixture.AuthorizationCalls;
        for (int i = 0; i < 50; i++) await thumbnails.SetViewportAsync(Scope, Image(pages: 5), i % 2 == 0 ? [0, 1, 2, 3] : [0, 1, 2, 3, 4]);
        thumbnails.CancelPending(); await thumbnails.SetViewportAsync(Scope, Image(pages: 5), [0, 1, 2, 3, 4]);
        Assert.Equal(renders, fixture.Render.Requests.Count); Assert.Equal(reads, fixture.AuthorizationCalls);
        Assert.NotEmpty(thumbnails.Error); Assert.All(thumbnails.Visible, row => { Assert.Null(row.Frame); Assert.NotEmpty(row.Error); });
        Assert.True(thumbnails.RetrySuppressedCount >= 200);
        await thumbnails.SetViewportAsync(Scope, Image(pages: 5), [0, 1, 2, 3, 4], forceRefresh: true);
        Assert.Equal(renders + 1, fixture.Render.Requests.Count);
        fixture.Render.BeforeReturn = null; fixture.Store.Set(new(1, 10, false, [Image(pages: 4)]));
        await thumbnails.SetViewportAsync(Scope, Image(pages: 4), [0, 1, 2, 3]);
        Assert.All(thumbnails.Visible, row => Assert.NotNull(row.Frame)); Assert.Empty(thumbnails.Error);
    }

    [Fact]
    public async Task PageLocalTerminalFailureKeepsHealthyFrameAndDoesNotRetryFailedPage()
    {
        var fixture = new Fixture(); await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog);
        await thumbnails.SetViewportAsync(Scope, Image(), [0]); var healthy = thumbnails.Visible[0].Frame;
        fixture.Render.BeforeReturn = _ => throw new ThumbnailRenderException("Unsupported", new("Decode", "UnsupportedCompression"), "Controlled page refusal");
        await thumbnails.SetViewportAsync(Scope, Image(), [0, 1]); int calls = fixture.Render.Requests.Count;
        await thumbnails.SetViewportAsync(Scope, Image(), [0]); await thumbnails.SetViewportAsync(Scope, Image(), [0, 1]);
        Assert.Same(healthy, thumbnails.Visible[0].Frame); Assert.NotEmpty(thumbnails.Visible[1].Error); Assert.Equal(calls, fixture.Render.Requests.Count);
    }

    [Fact]
    public async Task ThumbnailBypassesOverlayPortWhileFullViewStillComposes()
    {
        var fixture = new Fixture(); var overlay = new CountingOverlay();
        var catalog = new DocumentContentCatalog(fixture.Store, fixture.Store, fixture.Render, NullLogger<DocumentContentCatalog>.Instance, overlays: overlay);
        await catalog.PrepareThumbnailsAsync(Scope, Image(), default);
        var thumbnail = await catalog.RenderAsync(Scope, Image(), 0, 240, 320, 0, CancellationToken.None, DocumentRenderPurpose.Thumbnail);
        Assert.Equal(PageRenderPurpose.Thumbnail, thumbnail.Purpose); Assert.Equal(0, overlay.Calls);
        await catalog.RenderAsync(Scope, Image(), 0, 800, 800, 0, CancellationToken.None);
        Assert.Equal(1, overlay.Calls);
    }
    private sealed class CountingOverlay : IDocumentPageOverlayComposer, IDocumentImageDisplayOverlayLoader, IDocumentImageDisplayOverlays
    {
        internal int Calls;
        public long EncodedBytes => 0;
        public Task<IDocumentImageDisplayOverlays> LoadDisplayOverlaysAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token) => Task.FromResult<IDocumentImageDisplayOverlays>(this);
        public Task<PageFrame> ComposeAsync(int page, int view, int stored, PageFrame frame, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; return Task.FromResult(frame); }
        public Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int pageIndex, int viewQuarterTurns, int expectedStoredQuarterTurns, PageFrame frame, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; return Task.FromResult(frame); }
    }
    [Fact]
    public async Task ImageContextUsesMetadataDuringPendingDecodeAndClearsForDataOnly()
    {
        var fixture = new Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        var changes = new List<bool>();
        preview.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(preview.HasImageContext)) changes.Add(preview.HasImageContext); };
        Assert.False(preview.HasImageContext);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Render.BeforeReturn = _ => { entered.TrySetResult(); return release.Task; };
        var pending = preview.SelectContextAsync(Scope, Details());
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(preview.HasImageContext); Assert.Null(preview.Frame);
        preview.Clear(); Assert.False(preview.HasImageContext);
        release.SetResult(); await pending; Assert.Null(preview.Frame); Assert.False(preview.HasImageContext);
        fixture.Render.BeforeReturn = null;
        await preview.SelectContextAsync(Scope, Details()); Assert.True(preview.HasImageContext);
        await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1));
        Assert.False(preview.HasImageContext); Assert.Null(preview.Frame);
        await preview.SelectVariantAsync(Image().Key); Assert.True(preview.HasImageContext);
        Assert.Contains(true, changes); Assert.False(changes[^2]); Assert.True(changes[^1]);
    }

    [Fact]
    public async Task PendingDemoRendererShutdownCancelsActiveAndQueuedRequests()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var renderer = new SimulatedContentRenderer(true, () => entered.TrySetResult());
        var image = new DocumentImage(10, 1, "PDF", 3, [], 0);
        var active = renderer.RenderAsync(image, 0, 240, 320, 0, default);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var queued = renderer.RenderAsync(image, 1, 240, 320, 0, default);
        Assert.False(active.IsCompleted); Assert.False(queued.IsCompleted);
        await renderer.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => active);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued);
    }
    [Fact]
    public void VariantOrderKeepsOrdinaryBeforePrintedAndMainOriginalFlagsIndependent()
    {
        var first = Image(10, days: -1) with { OriginalStorageId = 0 }; var printed = Image(12, printed: 3, days: 2);
        var snapshot = new DocumentContentSnapshot(1, 10, true, [printed, first, Image(11)]); var variants = snapshot.Variants();
        Assert.Equal(new[] { 11, 10, 12, 1 }, variants.Select(x => x.Key.Value));
        var main = Assert.Single(variants, x => x.IsMain); Assert.False(main.Image!.HasOriginal); Assert.False(main.Image.IsPrinted);
        Assert.True(variants[2].Image!.HasOriginal); Assert.True(variants[2].Image!.IsPrinted);
        Assert.Equal(Image(10).Key, snapshot.Select(null)); Assert.Equal(Image(12).Key, snapshot.Select(Image(12).Key));
        Assert.Equal(ContentVariantKind.ElectronicData, (snapshot with { MainImageId = 999 }).Select(null)!.Value.Kind);
    }
    [Fact]
    public async Task ExactNonMainImageAndStoredRotationNeverFallBackToMain()
    {
        var fixture = new Fixture(); fixture.Store.SetRotation(11, 1, 3);
        await fixture.Catalog.PrepareThumbnailsAsync(Scope, Image(11, days: -1), default);
        await fixture.Catalog.RenderAsync(Scope, Image(11, days: -1), 1, 240, 320, 2, default);
        var request = Assert.Single(fixture.Render.Requests); Assert.Equal(11, request.Image.ImageId); Assert.Equal(1, request.Page); Assert.Equal(1, request.Rotation);
        Assert.Equal(1000, request.Image.DeclaredBytes); Assert.Equal(2,fixture.AuthorizationCalls);
    }
    [Fact]
    public async Task StaleImageRevisionFailsBeforeDecoder()
    {
        var fixture = new Fixture(); await Assert.ThrowsAsync<DocumentContentException>(() => fixture.Catalog.RenderAsync(Scope, Image() with { Bytes = 1001 }, 0, 240, 320, 0, default));
        Assert.Empty(fixture.Render.Requests);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RevocationOrRotationChangeDuringDecodeRejectsLatePixels(bool rotation)
    {
        var fixture = new Fixture(); await fixture.Catalog.PrepareThumbnailsAsync(Scope, Image(), default);
        fixture.Render.BeforeReturn = _ => { if (rotation) fixture.Store.SetRotation(10, 0, 1); else fixture.Authorized = false; fixture.Catalog.InvalidateDisplay(Scope,1,"ActualChangeNotification"); return Task.CompletedTask; };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => fixture.Catalog.RenderAsync(Scope, Image(), 0, 240, 320, 0, default));
        Assert.Single(fixture.Render.Requests);
    }
    [Fact]
    public async Task VariantSwitchAndExternalRefreshPreserveIndependentViewportAndClearRevokedPixels()
    {
        var fixture = new Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog);
        await preview.SelectContextAsync(Scope, Details()); await preview.SelectVariantAsync(Image(11).Key);
        await preview.GoToPageAsync("3"); await preview.RotateAsync(); await preview.ZoomAsync(1); preview.CaptureScroll(new(.25, .75));
        await preview.SelectVariantAsync(Image(10).Key); Assert.Equal(0, preview.PageIndex);
        await preview.SelectVariantAsync(Image(11).Key); Assert.Equal(2, preview.PageIndex); Assert.Equal(1, preview.QuarterTurns); Assert.Equal(1600, preview.Resolution);
        Assert.Equal(1.25, preview.DisplayScale); // Display zoom has not changed the decode resolution since the merged display policy.
        Assert.Equal(new ViewportScrollPosition(.25, .75), preview.ScrollPosition);
        await preview.RefreshContextAsync(Scope, Details()); Assert.Equal(2, preview.PageIndex); Assert.Equal(Image(11).Key, preview.SelectedVariant);
        fixture.Authorized = false; await preview.RefreshContextAsync(Scope, Details()); Assert.Null(preview.Frame); Assert.Empty(preview.Variants);
    }
    [Fact]
    public async Task RemovedSelectedVariantUsesExplicitDataFallbackWithoutInventingMainImage()
    {
        var fixture = new Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog); await preview.SelectContextAsync(Scope, Details());
        fixture.Store.Set(new(1, 10, true, [Image(11)])); await preview.RefreshContextAsync(Scope, Details());
        Assert.Equal(ContentVariantKind.ElectronicData, preview.SelectedVariant!.Value.Kind); Assert.Null(preview.Frame);
        Assert.Single(fixture.Render.Requests);
    }
    [Fact]
    public async Task CancelledVariantGuardKeepsOldPixelsAndDelayedGuardCannotReplaceNewDocument()
    {
        var fixture = new Fixture(); await using var preview = new PreviewViewModel(fixture.Catalog); var guard = new Guard(); preview.ConfigureTransitionGuard(guard);
        await preview.SelectContextAsync(Scope, Details()); var old = preview.Frame; await preview.SelectVariantAsync(Image(11).Key);
        Assert.Same(old, preview.Frame); Assert.Equal(Image(10).Key, preview.SelectedVariant);
        guard.Delay = new(TaskCreationOptions.RunContinuationsAsynchronously); var pending = preview.SelectVariantAsync(Image(11).Key);
        Assert.True(preview.IsTransitionBusy); await preview.SelectContextAsync(Scope, Details(2)); guard.Delay.SetResult(true); await pending;
        Assert.Equal(2, preview.ContentDocumentId); Assert.Equal(new DocumentContentKey(ContentVariantKind.Image, 20), preview.SelectedVariant);
    }
    [Fact]
    public async Task ThumbnailViewportRetainsReadyRowsAndRevocationNotificationClearsAuthority()
    {
        var fixture = new Fixture(); fixture.Store.Set(new(1, 10, false, [Image(pages: 200)])); await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog);
        await thumbnails.SetViewportAsync(Scope, Image(pages: 200), [8, 9], prefetch: [10, 11]);
        Assert.Equal(new[] { 8, 9, 10, 11 }, fixture.Render.Requests.Select(x => x.Page)); Assert.Equal(2, thumbnails.Visible.Count);
        var retained = thumbnails.Visible[1]; var frame = retained.Frame;
        int reads = fixture.AuthorizationCalls; await thumbnails.SetViewportAsync(Scope, Image(pages: 200), [9]);
        Assert.Equal(4, fixture.Render.Requests.Count); Assert.Equal(reads, fixture.AuthorizationCalls);
        Assert.Same(retained, Assert.Single(thumbnails.Visible)); Assert.Same(frame, retained.Frame);
        fixture.Authorized = false; fixture.Catalog.InvalidateDisplay(Scope,1,"ActualRevocationNotification"); thumbnails.Clear(); await thumbnails.SetViewportAsync(Scope, Image(pages: 200), [9]);
        Assert.All(thumbnails.Visible, row => Assert.Null(row.Frame)); Assert.Equal(0, thumbnails.CachedBytes); Assert.NotEmpty(thumbnails.Error);
    }
    [Fact]
    public async Task AddedPageDoesNotCancelRetainedPendingDecodeOrRegenerateReadyPages()
    {
        var fixture = new Fixture(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken decoding = default;
        fixture.Render.BeforeReturn = token => { decoding = token; entered.TrySetResult(); return release.Task; };
        await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog);
        Task first = thumbnails.SetViewportAsync(Scope, Image(), [0]); await entered.Task;
        var row = Assert.Single(thumbnails.Visible);
        Task second = thumbnails.SetViewportAsync(Scope, Image(), [0, 1]);
        Assert.False(decoding.IsCancellationRequested); Assert.Same(row, thumbnails.Visible[0]);
        release.SetResult(); await Task.WhenAll(first, second);
        Assert.Equal(new[] { 0, 1 }, fixture.Render.Requests.Select(request => request.Page));
        int reads = fixture.AuthorizationCalls; var frames = thumbnails.Visible.Select(value => value.Frame).ToArray();
        await thumbnails.SetViewportAsync(Scope, Image(), [0, 1]);
        Assert.Equal(reads, fixture.AuthorizationCalls); Assert.Equal(2, fixture.Render.Requests.Count);
        Assert.Same(frames[0], thumbnails.Visible[0].Frame); Assert.Same(frames[1], thumbnails.Visible[1].Frame);
    }
    [Fact]
    public async Task SupersededThumbnailViewportReleasesOffscreenRowsAndIgnoresLateFrame()
    {
        var fixture = new Fixture(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); fixture.Render.BeforeReturn = _ => { entered.TrySetResult(); return release.Task; };
        await using var thumbnails = new ViewportThumbnailViewModel(fixture.Catalog); var old = thumbnails.SetViewportAsync(Scope, Image(), [0]);
        await entered.Task; var row = Assert.Single(thumbnails.Visible); var next = thumbnails.SetViewportAsync(Scope, Image(), [2]); release.SetResult(); await Task.WhenAll(old, next);
        Assert.Null(row.Frame); Assert.Equal(2, Assert.Single(thumbnails.Visible).PageIndex); Assert.NotNull(thumbnails.Visible[0].Frame);
    }
    [Fact]
    public void CacheEvictionUsesByteBudgetAndRecentUseAndClearDropsAllReferences()
    {
        var cache = new DocumentRenditionCache(8, 2); DocumentRenditionKey Key(int page) => new(Scope, Image(), page, 1, 1, 0);
        PageFrame Frame() => new(3, 1, 1, [0, 0, 0, 255], 0); cache.Put(Key(0), Frame()); cache.Put(Key(1), Frame()); Assert.True(cache.TryGet(Key(0), out _));
        cache.Put(Key(2), Frame()); Assert.False(cache.TryGet(Key(1), out _)); Assert.True(cache.TryGet(Key(0), out _)); Assert.Equal(8, cache.Bytes);
        cache.Clear(); Assert.Equal(0, cache.Bytes); Assert.Equal(0, cache.Count);
    }
    [Fact]
    public async Task SameContextLeasesShareRendererUntilLastReleaseButDifferentOriginsNeverMerge()
    {
        var fixture = new Fixture(); var renderers = new List<Renderer>(); await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => { var renderer = new Renderer(); renderers.Add(renderer); return renderer; }, NullLogger<DocumentContentCatalog>.Instance);
        var first = await registry.AcquireAsync(new(Scope, 1), default); var second = await registry.AcquireAsync(new(Scope, 1), default);
        var another = await registry.AcquireAsync(new(new DocumentNodeContext(1), 1), default); Assert.Equal(2, renderers.Count); Assert.Same(first.Content, second.Content);
        Assert.NotSame(first.Content, another.Content); await first.DisposeAsync(); Assert.Equal(0, renderers[0].Disposals); Assert.True(first.Lifetime.IsCancellationRequested);
        await second.DisposeAsync(); Assert.Equal(1, renderers[0].Disposals); await another.DisposeAsync(); Assert.Equal(1, renderers[1].Disposals);
    }
    [Fact]
    public async Task RetiringRendererDoesNotHoldRegistryGateAndStillCountsAgainstCapacity()
    {
        var fixture = new Fixture(); var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstRenderer = new Renderer { OnDispose = () => release.Task }; int created = 0;
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store, () => ++created == 1 ? firstRenderer : new Renderer(), NullLogger<DocumentContentCatalog>.Instance, maximumSessions: 2);
        var first = await registry.AcquireAsync(new(Scope, 1), default); var closing = first.DisposeAsync().AsTask();
        var other = await registry.AcquireAsync(new(Scope, 2), default).WaitAsync(TimeSpan.FromSeconds(1));
        try { await Assert.ThrowsAsync<DocumentContentException>(() => registry.AcquireAsync(new(Scope, 3), default)); }
        finally { release.SetResult(); await closing; await other.DisposeAsync(); }
    }
    [Fact]
    public async Task CompletedCopyResultSurvivesRefreshOnlyForItsExactAuthorizedRevision()
    {
        var fixture = new Fixture();
        using var events = new ArchiveCopyEvents();
        await using var preview = new PreviewViewModel(fixture.Catalog);
        preview.ConfigureArchiveCopies(new(fixture.Store, fixture.Store, fixture.Store, events,
            NullLogger<ArchiveCopyWorkflow>.Instance), 2);
        await preview.SelectContextAsync(Scope, Details());
        Assert.Equal(ArchiveCopyOutcome.Queued, await fixture.Store.RequestAsync(Scope, 1, 10, 2, default));
        Assert.True(fixture.Store.CompleteCopy(10));
        await preview.RequestArchiveCopyAsync();
        Assert.StartsWith("Копия зарегистрирована", preview.CopyStatus);
        await preview.RefreshContextAsync(Scope, Details());
        Assert.StartsWith("Копия зарегистрирована", preview.CopyStatus);
        await preview.SelectVariantAsync(Image(11).Key);
        Assert.Empty(preview.CopyStatus);
        await preview.SelectVariantAsync(Image(10).Key);
        await preview.RequestArchiveCopyAsync();
        fixture.Store.Set(new(1, 10, true, [Image() with { Bytes = 1001 }, Image(11, days: -1), Image(12, printed: 3)]));
        await preview.RefreshContextAsync(Scope, Details());
        Assert.Empty(preview.CopyStatus);
        await preview.RequestArchiveCopyAsync();
        Assert.StartsWith("Копия зарегистрирована", preview.CopyStatus);
        fixture.Authorized = false;
        await preview.RefreshContextAsync(Scope, Details());
        Assert.Empty(preview.CopyStatus);
        Assert.Null(preview.Frame);
    }

    [Fact]
    public void LinkedHintDependenciesIncludeSourceAndTargetWithoutChangingReadAuthority()
    {
        Assert.Equal(new[] { 1, 2 }, DocumentNotificationDependencies.For(new DocumentNodeContext(1), 2));
        Assert.Equal(new[] { 1 }, DocumentNotificationDependencies.For(Scope, 1));
    }
    private sealed class Guard : IContentTransitionGuard
    {
        internal TaskCompletionSource<bool>? Delay;
        public Task<bool> CanLeaveAsync(ContentVariantTransition request, CancellationToken token) => Delay?.Task ?? Task.FromResult(false);
    }
}
