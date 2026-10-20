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
public sealed class ArchiveSavedViewport63Tests
{
    [Theory]
    [InlineData("TIF", false)]
    [InlineData("TIF", true)]
    [InlineData("PDF", false)]
    [InlineData("PDF", true)]
    public async Task RefreshClampsSavedPageThroughCatalogWithoutMixingFrameGeometry(string format, bool cacheEnabled)
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-saved63-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string path = ArchiveImagePath.Resolve(root, 10, format);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            void Write(int pages) { File.Delete(path); if (format == "PDF") FixtureCorpus.WritePdf(path, pages: pages); else FixtureCorpus.WriteTiff(path, 64, 96, pages); }
            Write(7);
            long firstBytes = new FileInfo(path).Length;
            int reads = 0;
            var store = new SimulatedDocumentContent((_, _, _) => { reads++; return Task.FromResult(true); });
            var metadata = DocumentViewerContentTests.Image(pages: 7) with { Format = format, Bytes = firstBytes };
            store.Set(new(1, 10, false, [metadata]));
            var budget = new SourceSnapshotBudget(new());
            var notices = new Notices();
            string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
            await using var renderer = new ProcessPageRenderer(worker, NullLogger<ProcessPageRenderer>.Instance, mismatchOutbox: notices, sourceBudget: budget);
            var catalog = new DocumentContentCatalog(store, new Locations(root), renderer, NullLogger<DocumentContentCatalog>.Instance,
                new DocumentFullPageCache(new(Enabled: cacheEnabled)));
            await using var viewer = new PreviewViewModel(catalog);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(40));
            await viewer.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details(), timeout.Token);
            await viewer.GoToPageAsync("6");
            Assert.Equal(5, viewer.PageIndex);
            Write(3);
            long secondBytes = new FileInfo(path).Length;
            await viewer.RefreshContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details(), timeout.Token);
            var frame = Assert.IsType<PageFrame>(viewer.Frame);
            Assert.Equal(2, viewer.PageIndex);
            Assert.Equal(2, viewer.NavigationPageIndex);
            Assert.Equal(3, viewer.NavigationPageCount);
            Assert.Equal(2, frame.SourceGeometry!.PageIndex);
            Assert.False(viewer.IsBusy);
            Assert.Equal(2, budget.SourceOpenCount);
            Assert.Equal(firstBytes + secondBytes, budget.SourceReadBytes);
            Assert.Contains(notices.Items, item => item.DatabasePages == 7 && item.ActualPages == 3);
            File.Delete(path);
            int preparedReads = reads;
            await viewer.GoToBoundaryAsync(false);
            await viewer.GoToBoundaryAsync(true);
            Assert.Equal(2, viewer.PageIndex);
            Assert.Equal(preparedReads, reads);
            Assert.Equal(2, budget.SourceOpenCount);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class Locations(string root) : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
            => Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "fixture", root, true)]);
    }
    private sealed class Notices : IPageCountMismatchOutbox
    {
        internal readonly List<PageCountMismatchNotice> Items = [];
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token) { Items.Add(notice); return Task.CompletedTask; }
    }
}
