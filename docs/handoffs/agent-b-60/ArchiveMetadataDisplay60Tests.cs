using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class ArchiveMetadataDisplay60Tests
{
    [Theory]
    [InlineData(7, 1)]
    [InlineData(1, 2)]
    public async Task DisplayUsesActualPagesWithoutChangingDatabaseMetadataOrReadingAgain(int databasePages, int actualPages)
    {
        int reads = 0;
        var scope = DocumentViewerContentTests.Scope;
        var metadata = DocumentViewerContentTests.Image(pages: databasePages);
        var store = new SimulatedDocumentContent((context, id, token) => { reads++; return Task.FromResult(true); });
        store.Set(new(1, 10, true, [metadata]));
        var renderer = new Renderer(actualPages);
        var catalog = new DocumentContentCatalog(store, store, renderer, NullLogger<DocumentContentCatalog>.Instance);
        await using var viewer = new PreviewViewModel(catalog);
        await viewer.SelectContextAsync(scope, DocumentViewerContentTests.Details());
        Assert.NotNull(viewer.Frame);
        Assert.Equal(actualPages, viewer.NavigationPageCount);
        Assert.Equal(databasePages, viewer.SelectedImage!.Pages);
        int afterLoad = reads;
        await viewer.LoadThumbnailsAsync(Enumerable.Range(0, actualPages).ToArray());
        Assert.All(viewer.Thumbnails!.Visible, row => Assert.NotNull(row.Frame));
        for (int i = 1; i < actualPages; i++) await viewer.NextCommand.ExecuteAsync();
        Assert.Equal(actualPages - 1, viewer.PageIndex);
        Assert.Equal(afterLoad, reads);
        Assert.Equal(databasePages, viewer.SelectedImage.Pages);
    }

    private sealed class Renderer(int pages) : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int pageIndex, int width, int height, int turns, CancellationToken token)
        {
            Assert.InRange(pageIndex, 0, pages - 1);
            return Task.FromResult(new PageFrame(pages, 1, 1, [0, 0, 0, 255], 0));
        }
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int pageIndex, int width, int height, int turns, CancellationToken token)
            => (await RenderAsync(image, pageIndex, width, height, turns, token)) with { Purpose = PageRenderPurpose.Thumbnail };
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
