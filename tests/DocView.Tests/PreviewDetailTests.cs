using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class PreviewDetailTests
{
    [Fact]
    public async Task RapidPageNavigationDecodesOnlyTheLatestSourceDetail()
    {
        var image = DocumentViewerContentTests.Image() with { Format = "TIF" };
        var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        store.Set(new(1, image.ImageId, false, [image]));
        await using var renderer = new RegionalRenderer("Pixels");
        await using var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        preview.SetDetailViewport(preview.CalculateDetailViewport(1200, 1600, new(400, 500), 0, 0));
        await preview.ChangePageAsync(1);
        preview.SetDetailViewport(preview.CalculateDetailViewport(1200, 1600, new(400, 500), 0, 0));
        await Until(() => preview.DetailFrame is not null);
        Assert.Equal(1, renderer.RegionCalls);
        Assert.Equal(1, renderer.LastRegionPage);
        Assert.Equal(1, preview.PageIndex);
    }
    [Fact]
    public async Task IdleDetailConsumerDoesNotRetainClearedOverviewPixels()
    {
        var image = DocumentViewerContentTests.Image();
        var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
        store.Set(new(1, image.ImageId, false, [image]));
        await using var renderer = new RegionalRenderer("PdfPoints");
        await using var preview = new PreviewViewModel(new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance));
        var weak = await CaptureAndClearAsync(preview);
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        Assert.False(weak.TryGetTarget(out _));
    }
    private static async Task<WeakReference<byte[]>> CaptureAndClearAsync(PreviewViewModel preview)
    {
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var weak = new WeakReference<byte[]>(preview.Frame!.Pixels);
        preview.SetDetailViewport(preview.CalculateDetailViewport(1200, 1600, new(400, 500), 0, 0));
        await Until(() => preview.DetailFrame is not null);
        preview.Clear(); await Task.Delay(20);
        return weak;
    }
    [Theory]
    [InlineData("Pixels", "TIF")]
    [InlineData("PdfPoints", "PDF")]
    public async Task DetailUsesNativeGeometryReauthorizesAndCannotPublishAfterClear(string space, string format)
    {
        var image = DocumentViewerContentTests.Image() with { Format = format };
        int authority = 0;
        var store = new SimulatedDocumentContent((_, _, ct) => { ct.ThrowIfCancellationRequested(); authority++; return Task.FromResult(true); });
        store.Set(new(1, image.ImageId, false, [image]));
        await using var renderer = new RegionalRenderer(space);
        var catalog = new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var overview = preview.Frame;
        var intent = preview.CalculateDetailViewport(1200, 1600, new(400, 500, 1.25, 1.5), 137, 211)!;
        Assert.NotNull(intent); Assert.True(intent.Source.Width > 0); Assert.True(intent.Width <= PageProtocol.MaxDimension);
        int before = authority;
        preview.SetDetailViewport(intent);
        await Until(() => preview.DetailFrame is not null);
        Assert.Same(overview, preview.Frame); Assert.Equal(intent.Source.X, renderer.LastRegion!.X);
        Assert.True(authority >= before + 2); // Existing catalog authority before and after ROI render.
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        renderer.BeforeRegion = async _ => { entered.TrySetResult(); await release.Task; }; // Deliberately ignores cancellation.
        preview.SetDetailViewport(intent with { Source = new(intent.Source.X + 1, intent.Source.Y, intent.Source.Width, intent.Source.Height) });
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); preview.Clear(); release.SetResult();
        await preview.DisposeAsync(); Assert.Null(preview.DetailFrame); Assert.Null(preview.Frame);
    }
    private static async Task Until(Func<bool> ready)
    { using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5)); while (!ready()) await Task.Delay(10, deadline.Token); }
    private sealed class RegionalRenderer(string space) : IImagePageRenderer, IImageRegionRenderer
    {
        internal PageRenderRegion? LastRegion;
        internal int RegionCalls, LastRegionPage;
        internal Func<CancellationToken, Task>? BeforeRegion;
        private PageFrame Frame(DocumentImage image, int page, int turns) => new(image.DeclaredPages, 600, 800, new byte[600 * 800 * 4], 0)
        { SourceGeometry = new(12000, 16000, space, page, turns) };
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token)
            => Task.FromResult(Frame(image, page, turns));
        public async Task<PageFrame> RenderRegionAsync(DocumentImage image, int page, int width, int height, int turns, PageRenderRegion region, CancellationToken token)
        {
            RegionCalls++; LastRegionPage = page;
            LastRegion = region; if (BeforeRegion is not null) await BeforeRegion(token);
            return new(image.DeclaredPages, width, height, new byte[width * height * 4], 0)
            { SourceGeometry = new(12000, 16000, space, page, turns) };
        }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
