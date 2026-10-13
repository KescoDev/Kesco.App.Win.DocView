using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ThumbnailWarm57Tests
{
    private sealed class Reader : IDocumentContentReader, IArchiveLocationProvider, IDocumentPageRotationReader
    {
        internal readonly DocumentImageMetadata Image = DocumentViewerContentTests.Image(pages: 12);
        internal int Reads;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int id, CancellationToken ct)
            => Task.FromResult<DocumentContentSnapshot?>(new(1, Image.ImageId, false, [Image]));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int id, int image, int page, CancellationToken ct)
        { Reads++; return Task.FromResult<DocumentImagePage?>(new(Image, 0)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int id, int image, CancellationToken ct)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "fixture", "fixture://source", true)]); }
        public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int image, IReadOnlyList<int> pages, CancellationToken ct)
        { Reads++; return Task.FromResult<IReadOnlyDictionary<int, int>>(pages.ToDictionary(p => p, _ => 0)); }
    }
    private sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer, IImageRegionRenderer
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Block, Cancelled;
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int w, int h, int turns, CancellationToken ct)
            => Task.FromResult(new PageFrame(image.DeclaredPages, 60, 80, new byte[60 * 80 * 4], 0) { SourceGeometry = new(600, 800, "PdfPoints", page, turns) });
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int w, int h, int turns, CancellationToken ct)
        {
            if (Block)
            {
                Entered.TrySetResult();
                using var registration = ct.Register(() => Cancelled = true);
                await Release.Task.WaitAsync(ct);
            }
            return (await RenderAsync(image, page, w, h, turns, ct)) with { Purpose = PageRenderPurpose.Thumbnail };
        }
        public Task<PageFrame> RenderRegionAsync(DocumentImage image, int page, int w, int h, int turns, PageRenderRegion region, CancellationToken ct)
            => RenderAsync(image, page, w, h, turns, ct);
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    [Fact]
    public async Task WarmReturnPublishesReadyFrameBeforeAnyViewportNotificationWithoutSqlOrDecode()
    {
        var reader = new Reader(); var renderer = new Renderer();
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var lane = new ViewportThumbnailViewModel(catalog);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [0, 1]);
        var frame = lane.Visible[0].Frame; await lane.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [5]);
        int reads = reader.Reads; long decodes = lane.DecodeCount;
        bool sawBlank = false;
        lane.PropertyChanged += (_, _) => sawBlank |= lane.Visible.Any(p => p.Frame is null);
        await lane.SetViewportAsync(DocumentViewerContentTests.Scope, reader.Image, [0]);
        Assert.False(sawBlank); Assert.Same(frame, lane.Visible[0].Frame);
        Assert.Equal(reads, reader.Reads); Assert.Equal(decodes, lane.DecodeCount); Assert.Equal(1, lane.WarmRestoreCount);
    }
    [Fact]
    public async Task NewPdfDetailIntentCannotCancelRetainedBaseThumbnailDemand()
    {
        var reader = new Reader(); var renderer = new Renderer();
        var catalog = new DocumentContentCatalog(reader, reader, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        renderer.Block = true; var thumbnails = preview.LoadThumbnailsAsync([0]);
        await renderer.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        var viewport = preview.CalculateDetailViewport(1200, 1600, new(400, 500), 0, 0);
        Assert.NotNull(viewport); preview.SetDetailViewport(viewport);
        renderer.Release.SetResult(); await thumbnails.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(renderer.Cancelled); Assert.NotNull(preview.Thumbnails!.Visible[0].Frame);
    }
}
