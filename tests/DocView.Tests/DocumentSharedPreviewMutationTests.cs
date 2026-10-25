using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentViewerContentTests;

namespace DocView.Tests;

public sealed class DocumentSharedPreviewMutationTests
{
    [Fact]
    public async Task PageAndViewportAfterMutationCannotCreateAdmissionBeforeOwnedRefresh()
    {
        var fixture = new Fixture();
        await using var preview = new PreviewViewModel(fixture.Catalog);
        var context = new WorkDocumentContext(new(4, null));
        await preview.SelectContextAsync(context, Details());
        preview.ClearSavedContent(1, [Image().ImageId]);
        int reads = fixture.AuthorizationCalls;
        await preview.GoToPageAsync("2");
        await preview.LoadThumbnailsAsync([0, 1, 2]);
        Assert.Equal(reads, fixture.AuthorizationCalls);
        Assert.All(preview.Thumbnails!.Visible, row => { Assert.Null(row.Frame); Assert.Empty(row.Error); });
        Assert.Empty(preview.Thumbnails.Error);
        await preview.RefreshSavedContentAsync(1, default);
        reads = fixture.AuthorizationCalls;
        await preview.LoadThumbnailsAsync([0, 1, 2]);
        Assert.All(preview.Thumbnails.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        await preview.GoToPageAsync("3");
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }

    [Fact]
    public async Task CancelledFirstPreparationWaitCannotPoisonAnotherLiveWaiter()
    {
        var fixture = new Fixture();
        var reader = new PausedReader(fixture.Store);
        var catalog = new DocumentContentCatalog(reader, fixture.Store, fixture.Render, NullLogger<DocumentContentCatalog>.Instance);
        await using var lane = new ViewportThumbnailViewModel(catalog);
        var context = new WorkDocumentContext(new(4, null));
        using var firstCancellation = new CancellationTokenSource();
        var first = lane.PrepareImageLoadAsync(context, Image(), firstCancellation.Token);
        await reader.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var second = lane.PrepareImageLoadAsync(context, Image(), default);
        firstCancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        reader.Release.TrySetResult();
        Assert.True((await second.WaitAsync(TimeSpan.FromSeconds(2))).IsCurrent);
        Assert.Equal(1, reader.PageReads); Assert.Equal(1, lane.ImageLoadCount);
        int reads = fixture.AuthorizationCalls;
        await lane.SetViewportAsync(context, Image(), [0, 1, 2]);
        Assert.All(lane.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }

    [Fact]
    public async Task RetiredSnapshotWithoutCurrentAdmissionStaysEmptyWithoutErrorOrViewportIoUntilOwnedRefresh()
    {
        var fixture = new Fixture();
        await using var lane = new ViewportThumbnailViewModel(fixture.Catalog);
        var context = new WorkDocumentContext(new(4, null));
        await lane.PrepareImageLoadAsync(context, Image(), default);
        await lane.SetViewportAsync(context, Image(), [0, 1, 2]);
        fixture.Catalog.InvalidateDisplay(context, 1, "ConfirmedMutation", Image().ImageId);
        int reads = fixture.AuthorizationCalls, renders = fixture.Render.Requests.Count;
        for (int request = 0; request < 2; request++)
        {
            await lane.SetViewportAsync(context, Image(), [0, 1, 2]).WaitAsync(TimeSpan.FromSeconds(2));
            Assert.All(lane.Visible, row => { Assert.Null(row.Frame); Assert.Empty(row.Error); });
            Assert.Empty(lane.Error);
        }
        Assert.Equal(reads, fixture.AuthorizationCalls); Assert.Equal(renders, fixture.Render.Requests.Count);
        await fixture.Catalog.PrepareThumbnailsAsync(context, Image(), default); // Explicit owned image admission, not a viewport retry.
        reads = fixture.AuthorizationCalls;
        await lane.SetViewportAsync(context, Image(), [0, 1, 2]);
        Assert.All(lane.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }

    [Fact]
    public async Task RetiredSourceDoesNotPreventInitialAdmissionOfAnExplicitlySelectedNewRevision()
    {
        var fixture = new Fixture();
        await using var lane = new ViewportThumbnailViewModel(fixture.Catalog);
        var context = new WorkDocumentContext(new(4, null));
        await lane.SetViewportAsync(context, Image(), [0, 1, 2]);
        fixture.Catalog.InvalidateDisplay(context, 1, "ConfirmedMutation", Image().ImageId);
        await lane.SetViewportAsync(context, Image(), [0, 1, 2]);
        Assert.All(lane.Visible, row => Assert.Null(row.Frame));
        var changed = Image() with { ModifiedAt = Image().ModifiedAt.AddSeconds(1) };
        fixture.Store.Set(new(1, changed.ImageId, false, [changed]));
        await lane.SetViewportAsync(context, changed, [0, 1, 2]);
        Assert.All(lane.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
    }

    [Fact]
    public async Task NativeMutationAndSequentialSameContextRefreshKeepBothPreviewThumbnailSourcesUsableWithoutPageReads()
    {
        var fixture = new Fixture();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => new Renderer(), NullLogger<DocumentContentCatalog>.Instance);
        await using var main = new PreviewViewModel(registry);
        await using var child = new PreviewViewModel(registry);
        var context = new WorkDocumentContext(new(4, null));
        await main.SelectContextAsync(context, Details());
        await child.SelectContextAsync(context, Details());
        await main.LoadThumbnailsAsync([0, 1, 2]); await child.LoadThumbnailsAsync([0, 1, 2]);
        var changed = Image() with { ModifiedAt = Image().ModifiedAt.AddSeconds(1), Bytes = Image().Bytes + 1 };
        fixture.Store.Set(new(1, changed.ImageId, true, [changed]));
        await registry.InvalidateDocumentAsync(1, [changed.ImageId], default);
        main.ClearSavedContent(1, [changed.ImageId], sharedCatalogAlreadyInvalidated: true);
        child.ClearSavedContent(1, [changed.ImageId], sharedCatalogAlreadyInvalidated: true);
        await main.RefreshContextAsync(context, Details());
        await child.RefreshContextAsync(context, Details());
        Assert.Equal(changed, main.SelectedImage); Assert.Equal(changed, child.SelectedImage);
        Assert.NotNull(main.Frame); Assert.NotNull(child.Frame);
        int reads = fixture.AuthorizationCalls;
        await main.LoadThumbnailsAsync([0, 1, 2]); await child.LoadThumbnailsAsync([0, 1, 2]);
        Assert.All(main.Thumbnails!.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        Assert.All(child.Thumbnails!.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        Assert.Equal(reads, fixture.AuthorizationCalls);
        // A further explicit child refresh may invalidate its shared source, but must not poison
        // another still-visible lane which owns the exact same already-admitted metadata.
        await child.RefreshContextAsync(context, Details());
        reads = fixture.AuthorizationCalls;
        await main.LoadThumbnailsAsync([0, 1, 2]); await child.LoadThumbnailsAsync([0, 1, 2]);
        Assert.All(main.Thumbnails.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        Assert.All(child.Thumbnails.Visible, row => { Assert.NotNull(row.Frame); Assert.Empty(row.Error); });
        await main.GoToPageAsync("2"); await child.GoToPageAsync("3");
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }

    private sealed class PausedReader(IDocumentContentReader inner) : IDocumentContentReader, IDocumentPageRotationReader
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int PageReads;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
            => inner.ReadAsync(context, documentId, token);
        public async Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int imageId, int pageIndex, CancellationToken token)
        {
            PageReads++; Entered.TrySetResult(); await Release.Task.WaitAsync(token);
            return await inner.ReadPageAsync(context, documentId, imageId, pageIndex, token);
        }
        public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token)
            => ((IDocumentPageRotationReader)inner).ReadRotationsAsync(imageId, pages, token);
    }
}
