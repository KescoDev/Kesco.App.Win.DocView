using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using System.Data;
using System.Text.Json;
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
            Assert.True(viewer.Frame is not null, viewer.Status);
            Assert.Equal(3, viewer.NavigationPageCount);
            Assert.Equal(3, catalog.DisplayPageCount(DocumentViewerContentTests.Scope, metadata));
            int initialReads = reads, initialLocations = locations.Reads;
            var knownRange = await Assert.ThrowsAsync<ArchivePageRangeCorrectionException>(() => catalog.RenderAsync(
                DocumentViewerContentTests.Scope, metadata, 5, 64, 96, 0, deadline.Token));
            Assert.Equal(3, knownRange.ActualPages);
            var revalidation = await Assert.ThrowsAsync<ArchivePageRangeCorrectionException>(() => catalog.RevalidatePageAsync(
                DocumentViewerContentTests.Scope, metadata, 5, deadline.Token));
            Assert.Equal(3, revalidation.ActualPages);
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
    public async Task RestoredPositionBeyondActualRangeReturnsBoundedCorrectionAndReusesSnapshot(string format)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-range63-" + Guid.NewGuid().ToString("N"));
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
            var image = new DocumentImage(10, 1, format, 7, [root], 0, bytes + 10);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            var correction = await Assert.ThrowsAsync<ArchivePageRangeCorrectionException>(() => renderer.RenderAsync(image, 5, 64, 96, 0, deadline.Token));
            Assert.Equal(3, correction.ActualPages);
            Assert.Equal(3, Assert.Single(notices.Items).ActualPages);
            File.Delete(path);
            // A second consumer can restore the same stale position after another view
            // has already discovered the count. Cached correction must precede PageRange.
            var repeated = await Assert.ThrowsAsync<ArchivePageRangeCorrectionException>(() => renderer.RenderAsync(image, 5, 64, 96, 0, deadline.Token));
            Assert.Equal(3, repeated.ActualPages);
            var frame = await renderer.RenderAsync(image, correction.ActualPages - 1, 64, 96, 3, deadline.Token);
            Assert.Equal(3, frame.PageCount);
            Assert.Equal(2, frame.SourceGeometry!.PageIndex);
            Assert.Equal(3, frame.SourceGeometry.QuarterTurns);
            Assert.Equal(1, budget.SourceOpenCount);
            Assert.Equal(bytes, budget.SourceReadBytes);
            Assert.Equal(1, budget.AdmittedSnapshots);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData("TIF")]
    [InlineData("PDF")]
    public async Task StoredLatePageRotationAndStampSurviveAdvisoryPageCount(string format)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-latelayers63-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 10, format);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (format == "PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 64, 96, 3);
            var metadata = DocumentViewerContentTests.Image(pages: 1) with { Format = format, Bytes = new FileInfo(path).Length };
            var store = new SimulatedDocumentContent((_, _, _) => Task.FromResult(true));
            store.Set(new(1, 10, false, [metadata]));
            var sql = new RotationExecutor();
            var source = new CompleteReader(store, new SqlDocumentContentReader(sql, "fixture"));
            var stamps = new Stamps();
            var compositor = new Compositor();
            var service = new DocumentStampOverlayService(stamps, null!, NullLogger<DocumentStampOverlayService>.Instance, compositor, null!);
            var overlays = new DocumentStampPageComposer(source, null!, service, NullLogger<DocumentStampPageComposer>.Instance);
            await using var renderer = new ProcessPageRenderer(Worker, NullLogger<ProcessPageRenderer>.Instance, mismatchOutbox: new Notices());
            var catalog = new DocumentContentCatalog(source, new Locations(root), renderer, NullLogger<DocumentContentCatalog>.Instance, overlays: overlays);
            await using var viewer = new PreviewViewModel(catalog);
            await viewer.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
            Assert.NotNull(viewer.Frame);
            Assert.Equal(3, viewer.NavigationPageCount);
            File.Delete(path);
            int reads = source.Reads;
            await viewer.GoToBoundaryAsync(true);
            var frame = Assert.IsType<PageFrame>(viewer.Frame);
            Assert.Equal(2, viewer.PageIndex);
            Assert.Equal(3, frame.SourceGeometry!.QuarterTurns);
            Assert.Equal(2, frame.SourceGeometry.PageIndex);
            Assert.Equal(1, compositor.Calls);
            Assert.Equal(270, compositor.StoredDegrees);
            Assert.Equal(91, frame.Pixels[0]);
            await viewer.LoadThumbnailsAsync([2]);
            var thumbnail = Assert.Single(viewer.Thumbnails!.Visible).Frame;
            Assert.NotNull(thumbnail);
            Assert.Equal(3, thumbnail.SourceGeometry!.QuarterTurns);
            Assert.Equal(1, compositor.Calls); // Base-only thumbnails retain the rotation and omit the stamp.
            Assert.Equal(reads, source.Reads);
            Assert.Equal(1, sql.Calls);
            Assert.Equal(1, stamps.Reads);
            Assert.Equal(1, viewer.SelectedImage!.Pages);
        }
        finally { Directory.Delete(root, true); }
    }

    [Theory]
    [InlineData(3, 270, 10, false)]
    [InlineData(DocumentEditingState.MaximumPages + 1, 270, 10, true)]
    [InlineData(3, 45, 10, true)]
    [InlineData(3, 270, 11, true)]
    [InlineData(0, 270, 10, true)]
    public async Task CompleteSqlRotationsUseAbsoluteBoundsAndRetainIdentityAndAngles(int page, int degrees, int image, bool invalid)
    {
        var sql = new RotationExecutor { Page = page, Degrees = degrees, Image = image };
        var reader = new SqlDocumentContentReader(sql, "fixture");
        var metadata = DocumentViewerContentTests.Image(pages: 1);
        if (invalid) await Assert.ThrowsAsync<InvalidDataException>(() => reader.ReadImageRotationsAsync(DocumentViewerContentTests.Scope, metadata, default));
        else
        {
            var values = await reader.ReadImageRotationsAsync(DocumentViewerContentTests.Scope, metadata, default);
            Assert.Equal(3, values[2]);
        }
        Assert.Equal(1, sql.Calls);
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
    private sealed class RotationExecutor : IDatabaseExecutor
    {
        internal int Calls, Page = 3, Degrees = 270, Image = 10;
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Calls++;
            Assert.Equal("Content.ImageRotations", operation);
            return Task.FromResult<IReadOnlyList<T>>([JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(new { ImageId = Image, PageNumber = Page, Degrees }))!]);
        }
    }
    private sealed class CompleteReader(SimulatedDocumentContent store, SqlDocumentContentReader rotations) : IDocumentContentReader, IDocumentImageRotationReader
    {
        internal int Reads;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { Reads++; return store.ReadAsync(context, documentId, token); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token)
        { Reads++; return store.ReadPageAsync(context, documentId, imageId, pageIndex, token); }
        public Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        { Reads++; return rotations.ReadImageRotationsAsync(context, image, token); }
    }
    private sealed class Stamps : IDocumentStampOverlayReader, IDocumentImageStampReader
    {
        internal int Reads;
        public async Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope, CancellationToken token)
            => (await ReadImageDisplayStateAsync(scope, token))!.Stamps;
        public Task<DocumentImageDisplayOverlays?> ReadImageDisplayStateAsync(DocumentSignatureScope scope, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Reads++;
            return Task.FromResult<DocumentImageDisplayOverlays?>(new([new(new(new(91, 10, 1, 1, new(2026, 1, 1), 100, 9, 3, 0, 0, 100, 0), 3), [1, 2, 3])], false));
        }
        public Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope, int page, CancellationToken token) => throw new InvalidOperationException("No per-page SQL.");
        public Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope, int page, int signature, CancellationToken token) => throw new InvalidOperationException("No per-page SQL.");
    }
    private sealed class Compositor : IStampPageCompositor
    {
        internal int Calls, StoredDegrees;
        public async Task<PageFrame> ComposeStampsAsync(PageFrame frame, StampPageSpace page, AnnotationRasterTransform transform, int count, IAsyncEnumerable<EncodedStampLayer> layers, CancellationToken token)
        {
            Assert.Equal(1, count);
            await foreach (var layer in layers.WithCancellation(token))
            { Assert.Equal(new byte[] { 1, 2, 3 }, layer.Encoded.ToArray()); StoredDegrees = layer.Placement.SavedPageRotation; }
            Calls++;
            var pixels = frame.Pixels.ToArray(); pixels[0] = 91;
            return frame with { Pixels = pixels, SourceEvidence = null };
        }
    }
}
