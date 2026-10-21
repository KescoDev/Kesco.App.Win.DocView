using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class BackgroundViewportCancellation63Tests
{
    [Fact]
    public async Task OwnerCancellationWithDefaultDemandTokenTerminatesThePump()
    {
        using var owner = new CancellationTokenSource(); var renderer = new Renderer();
        var pending = new TaskCompletionSource<PageFrame>();
        renderer.Load = (image, page, soft, hard) =>
        {
            if (renderer.Calls.Count > 1) throw new InvalidOperationException("Repeated canceled owner demand.");
            hard.Register(() => pending.TrySetCanceled(hard)); return pending.Task;
        };
        await using var viewer = new ViewportThumbnailViewModel(Catalog(renderer), ownerLifetime: owner.Token);
        Task? operation = null;
        WithoutContext(() => operation = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(), [0]));
        Assert.Single(renderer.Calls); WithoutContext(owner.Cancel);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation!.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Single(renderer.Calls); Assert.Equal(0, viewer.CachedBytes); Assert.False(viewer.IsBusy);
    }

    [Fact]
    public async Task SourceSwitchPublishesNewDemandBeforeInlineHardCancellationResumesThePump()
    {
        var renderer = new Renderer(); var pending = new TaskCompletionSource<PageFrame>();
        renderer.Load = (image, page, soft, hard) =>
        {
            if (renderer.Calls.Count == 1)
            { hard.Register(() => pending.TrySetCanceled(hard)); return pending.Task; }
            return Task.FromResult(Frame(image, page));
        };
        await using var viewer = new ViewportThumbnailViewModel(Catalog(renderer));
        Task? first = null, second = null;
        WithoutContext(() => first = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(), [0]));
        Assert.Single(renderer.Calls);
        WithoutContext(() => second = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(11), [1]));
        await Task.WhenAll(first!, second!).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(new[] { 10, 11 }, renderer.Calls.Select(call => call.ImageId));
        Assert.Equal(11, Assert.Single(viewer.Visible).Frame!.Pixels[0]);
    }

    [Fact]
    public async Task ClearRemovesDemandBeforeInlineHardCancellationCanResumeOldWork()
    {
        var renderer = new Renderer(); var pending = new TaskCompletionSource<PageFrame>();
        renderer.Load = (image, page, soft, hard) =>
        {
            if (renderer.Calls.Count == 1)
            { hard.Register(() => pending.TrySetCanceled(hard)); return pending.Task; }
            return Task.FromResult(Frame(image, page));
        };
        await using var viewer = new ViewportThumbnailViewModel(Catalog(renderer));
        Task? operation = null;
        WithoutContext(() => operation = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Image(), [0]));
        WithoutContext(viewer.Clear); await operation!.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Single(renderer.Calls); Assert.Empty(viewer.Visible); Assert.Equal(0, viewer.CachedBytes); Assert.False(viewer.IsBusy);
    }

    [Fact]
    public async Task ARendererIgnoringSupersessionCannotPublishOrCacheTheObsoleteFrame()
    {
        var renderer = new Renderer(); var pending = new TaskCompletionSource<PageFrame>();
        renderer.Load = (image, page, soft, hard) => page == 0 ? pending.Task : Task.FromResult(Frame(image, page));
        await using var viewer = new ViewportThumbnailViewModel(Catalog(renderer));
        var image = DocumentViewerContentTests.Image();
        var first = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, image, [0]);
        var second = viewer.SetViewportAsync(DocumentViewerContentTests.Scope, image, [1]);
        Assert.True(renderer.Calls[0].Soft.IsCancellationRequested); Assert.False(renderer.Calls[0].Hard.IsCancellationRequested);
        pending.SetResult(Frame(new(10, 1, "PDF", 3, ["fixture://source"], 0), 0));
        await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, Assert.Single(viewer.Visible).PageIndex); Assert.NotNull(viewer.Visible[0].Frame);
        Assert.Equal(4, viewer.CachedBytes);
    }

    private static void WithoutContext(Action action)
    {
        var previous = SynchronizationContext.Current; SynchronizationContext.SetSynchronizationContext(null);
        try { action(); } finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private static DocumentContentCatalog Catalog(Renderer renderer)
    {
        var store = new SimulatedDocumentContent((_, _, token) => { token.ThrowIfCancellationRequested(); return Task.FromResult(true); });
        store.Set(new(1, 10, false, [DocumentViewerContentTests.Image(), DocumentViewerContentTests.Image(11)]));
        return new(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance);
    }

    private static PageFrame Frame(DocumentImage image, int page) => new(image.DeclaredPages, 1, 1, [(byte)image.ImageId, (byte)page, 0, 255], 0)
        { Purpose = PageRenderPurpose.Thumbnail };

    private sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer, IBackgroundImagePageRenderer
    {
        internal List<(int ImageId, int Page, CancellationToken Soft, CancellationToken Hard)> Calls { get; } = [];
        internal Func<DocumentImage, int, CancellationToken, CancellationToken, Task<PageFrame>> Load =
            (image, page, _, _) => Task.FromResult(Frame(image, page));
        public Task<PageFrame> RenderBackgroundThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight,
            int quarterTurns, CancellationToken supersession, CancellationToken required)
        { Calls.Add((image.ImageId, pageIndex, supersession, required)); return Load(image, pageIndex, supersession, required); }
        public Task<PageFrame> RenderBackgroundRegionAsync(DocumentImage image, int pageIndex, int width, int height,
            int quarterTurns, PageRenderRegion region, CancellationToken supersession, CancellationToken required) => throw new NotSupportedException();
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
            => throw new InvalidOperationException("Background route expected.");
        public Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int maxWidth, int maxHeight, int quarterTurns, CancellationToken token)
            => throw new InvalidOperationException("Explicit cancellation policy expected.");
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
