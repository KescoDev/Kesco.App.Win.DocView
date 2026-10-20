using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

[Collection("Decoder processes")]
public sealed class ArchiveSnapshotCompatibility63Tests
{
    [Theory]
    [InlineData("TIF", 7, 0, false)]
    [InlineData("TIF", 7, 10, true)]
    [InlineData("TIF", 1, 0, true)]
    [InlineData("TIF", 3, -10, false)]
    [InlineData("PDF", 7, 0, true)]
    [InlineData("PDF", 7, 10, false)]
    [InlineData("PDF", 1, 0, false)]
    [InlineData("PDF", 3, -10, true)]
    public async Task RealSnapshotCorrectsNavigationAndThumbnailsWithoutAnotherSourceOrMetadataRead(
        string format, int declaredPages, int sizeOffset, bool cacheEnabled)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-compatible63-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 10, format);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (format == "PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 3);
            long bytes = new FileInfo(path).Length;
            int reads = 0;
            var store = new SimulatedDocumentContent((_, _, token) =>
            { token.ThrowIfCancellationRequested(); reads++; return Task.FromResult(true); });
            var metadata = DocumentViewerContentTests.Image(pages: declaredPages) with { Format = format, Bytes = bytes + sizeOffset };
            store.Set(new(1, 10, false, [metadata]));
            var locations = new Locations(root);
            var budget = new SourceSnapshotBudget(new(8 * 1024 * 1024, 8 * 1024 * 1024));
            var notices = new Notices();
            await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance,
                mismatchOutbox: notices, sourceBudget: budget);
            var cache = new DocumentFullPageCache(new(Enabled: cacheEnabled));
            var catalog = new DocumentContentCatalog(store, locations, renderer, NullLogger<DocumentContentCatalog>.Instance, cache);
            await using var viewer = new PreviewViewModel(catalog);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            await viewer.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details(), deadline.Token);
            Assert.NotNull(viewer.Frame);
            Assert.Equal(3, viewer.NavigationPageCount);
            Assert.Equal(3, catalog.DisplayPageCount(DocumentViewerContentTests.Scope, metadata));
            int initialReads = reads, initialLocations = locations.Reads;
            // The admitted read handle has already closed; every remaining request must use the snapshot.
            File.Delete(path);
            await viewer.GoToBoundaryAsync(true);
            Assert.Equal(2, viewer.PageIndex);
            Assert.NotNull(viewer.Frame);
            await viewer.LoadThumbnailsAsync([0, 1, 2]);
            Assert.All(viewer.Thumbnails!.Visible, row => Assert.NotNull(row.Frame));
            await viewer.GoToBoundaryAsync(false);
            Assert.Equal(0, viewer.PageIndex);
            Assert.NotNull(viewer.Frame);
            Assert.Equal(initialReads, reads);
            Assert.Equal(initialLocations, locations.Reads);
            Assert.Equal(metadata, viewer.SelectedImage);
            Assert.Equal(1, budget.AdmittedSnapshots);
            Assert.Equal(1, budget.SourceOpenCount);
            Assert.Equal(bytes, budget.SourceReadBytes);
            Assert.Equal(bytes, budget.ReservedBytes);
            Assert.NotEmpty(notices.Items);
            Assert.All(notices.Items, notice =>
            { Assert.Equal(declaredPages, notice.DatabasePages); Assert.Equal(3, notice.ActualPages); Assert.Equal(bytes, notice.ActualBytes); });
            Assert.Equal(cacheEnabled, cache.Count > 0);
            // A real authority/version notification still invalidates the display, including a cache hit.
            catalog.InvalidateDisplay(DocumentViewerContentTests.Scope, 1, "ConfirmedVersionConflict");
            await Assert.ThrowsAsync<DocumentContentException>(() => catalog.RenderAsync(DocumentViewerContentTests.Scope,
                metadata, 0, 64, 96, 0, deadline.Token));
            Assert.Equal(initialReads, reads);
            Assert.Equal(1, budget.SourceOpenCount);
            Assert.Equal(0, budget.ReservedBytes);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("TIF")]
    [InlineData("PDF")]
    public async Task ThumbnailFirstDiscoversActualLastPageAndReusesItsSnapshot(string format)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-thumbfirst63-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 10, format);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (format == "PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 3);
            long bytes = new FileInfo(path).Length;
            var budget = new SourceSnapshotBudget(new(1024 * 1024, 1024 * 1024));
            var notices = new Notices();
            await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance,
                mismatchOutbox: notices, sourceBudget: budget);
            var image = new DocumentImage(10, 1, format, 1, [root], 0, bytes + 10);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var thumbnail = await renderer.RenderThumbnailAsync(image, 2, 64, 96, 0, deadline.Token);
            Assert.Equal(3, thumbnail.PageCount);
            Assert.Equal(PageRenderPurpose.Thumbnail, thumbnail.Purpose);
            File.Delete(path);
            var page = await renderer.RenderAsync(image, 2, 64, 96, 0, deadline.Token);
            Assert.Equal(3, page.PageCount);
            Assert.Equal(thumbnail.SourceGeneration, page.SourceGeneration);
            Assert.True(await renderer.IsSourceCurrentAsync(image, page, deadline.Token));
            Assert.Equal(1, budget.SourceOpenCount);
            Assert.Equal(bytes, budget.SourceReadBytes);
            Assert.All(notices.Items, notice => Assert.Equal(3, notice.ActualPages));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task WrongPhysicalFormatIsNotAcceptedAsMetadataCompatibility()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-format63-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 10, "PDF");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            FixtureCorpus.WriteTiff(path, 64, 96, 1);
            var notices = new Notices();
            var budget = new SourceSnapshotBudget(new(1024 * 1024, 1024 * 1024));
            await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance,
                mismatchOutbox: notices, sourceBudget: budget);
            var image = new DocumentImage(10, 1, "PDF", 7, [root], 0, new FileInfo(path).Length + 10);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            await Assert.ThrowsAsync<PreviewException>(() => renderer.RenderAsync(image, 0, 64, 96, 0, deadline.Token));
            Assert.Empty(notices.Items);
            Assert.Equal(0, budget.ReservedBytes);
            Assert.Equal(0, budget.AdmittedSnapshots);
        }
        finally { Directory.Delete(root, true); }
    }

    private static string Worker => Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
    private sealed class Locations(string root) : IArchiveLocationProvider
    {
        internal int Reads;
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Test", root, true)]); }
    }
    private sealed class Notices : IPageCountMismatchOutbox
    {
        internal readonly List<PageCountMismatchNotice> Items = [];
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Items.Add(notice); return Task.CompletedTask; }
    }
}
