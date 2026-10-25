using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentViewerContentTests;

namespace DocView.Tests;

public sealed class DocumentSavedContentInvalidationTests
{
    [Fact]
    public async Task ExactImageInvalidationRetiresAllLiveContextsWithoutReadsOrUnrelatedSnapshots()
    {
        var fixture = new Fixture();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => new Renderer(), NullLogger<DocumentContentCatalog>.Instance);
        var firstContext = new DocumentNodeContext(1);
        var secondContext = new WorkDocumentContext(new(1, null));
        await using var first = await registry.AcquireAsync(new(firstContext, 1), default);
        await using var second = await registry.AcquireAsync(new(secondContext, 1), default);
        var a = await first.Content.PrepareThumbnailsAsync(firstContext, Image(), default);
        var b = await second.Content.PrepareThumbnailsAsync(secondContext, Image(), default);
        var other = await first.Content.PrepareThumbnailsAsync(firstContext, Image(11, days: -1), default);
        int reads = fixture.AuthorizationCalls;
        await registry.InvalidateDocumentAsync(1, [10], default);
        Assert.Equal(reads, fixture.AuthorizationCalls);
        Assert.Same(other, await first.Content.PrepareThumbnailsAsync(firstContext, Image(11, days: -1), default));
        Assert.NotSame(a, await first.Content.PrepareThumbnailsAsync(firstContext, Image(), default));
        Assert.NotSame(b, await second.Content.PrepareThumbnailsAsync(secondContext, Image(), default));
    }

    [Fact]
    public async Task DisplayCancellationCanReenterRegistryWithoutItsRegistrationGateHeld()
    {
        var fixture = new Fixture(); var renderer = new Renderer();
        await using var registry = new DocumentSessionRegistry(fixture.Store, fixture.Store,
            () => renderer, NullLogger<DocumentContentCatalog>.Instance);
        var context = new DocumentNodeContext(1);
        await using var lease = await registry.AcquireAsync(new(context, 1), default);
        await lease.Content.PrepareThumbnailsAsync(context, Image(), default);
        await lease.Content.RenderAsync(context, Image(), 0, 50, 50, 0, default);
        Task<DocumentViewLease>? reentered = null;
        using var callback = renderer.Requests[0].Image.SourceLifetime.Register(() =>
        {
            reentered = registry.AcquireAsync(new(new DocumentNodeContext(2), 2), default);
            Assert.True(reentered.IsCompletedSuccessfully);
        });
        await registry.InvalidateDocumentAsync(1, [10], default).WaitAsync(TimeSpan.FromSeconds(2));
        Assert.NotNull(reentered);
        await (await reentered).DisposeAsync();
    }

    [Fact]
    public async Task VisibleClearIsRamOnlyAndExplicitFreshAdmissionRestoresZeroReadPageNavigation()
    {
        var fixture = new Fixture();
        await using var preview = new PreviewViewModel(fixture.Catalog);
        var context = new DocumentNodeContext(1);
        await preview.SelectContextAsync(context, Details());
        var frame = preview.Frame; Assert.NotNull(frame);
        int reads = fixture.AuthorizationCalls, renders = fixture.Render.Requests.Count;
        preview.ClearSavedContent(2, [10]); Assert.Same(frame, preview.Frame);
        preview.ClearSavedContent(1, [11]); Assert.Same(frame, preview.Frame);
        preview.ClearSavedContent(1, [10]);
        Assert.Null(preview.Frame); Assert.Equal(reads, fixture.AuthorizationCalls);
        Assert.Equal(renders, fixture.Render.Requests.Count);
        await preview.RefreshSavedContentAsync(1, default);
        Assert.NotNull(preview.Frame);
        reads = fixture.AuthorizationCalls;
        await preview.GoToPageAsync("2");
        Assert.Equal(reads, fixture.AuthorizationCalls);
    }
}
