using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class Ui59NavigationTests
{
    [Fact]
    public async Task LatestVariantIntentSurvivesCancellationIgnoringGuardAndIntermediateNotifications()
    {
        var f = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(f.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var guard = new Guard(); preview.ConfigureTransitionGuard(guard);
        var first = preview.SelectVariantAsync(DocumentViewerContentTests.Image(11).Key);
        var latest = preview.SelectVariantAsync(DocumentViewerContentTests.Image(12, printed: 3).Key);
        Assert.Equal(DocumentViewerContentTests.Image(12).Key, preview.RequestedVariant);
        Assert.Equal(DocumentViewerContentTests.Image(10).Key, preview.SelectedVariant);
        Assert.True(preview.CanSelectVariant);
        guard.Release.TrySetResult(true); await Task.WhenAll(first, latest).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DocumentViewerContentTests.Image(12).Key, preview.SelectedVariant);
        Assert.Equal(preview.SelectedVariant, preview.RequestedVariant);
        Assert.DoesNotContain(f.Render.Requests, x => x.Image.ImageId == 11);
    }

    [Fact]
    public async Task FastImageFormImageSelectionKeepsLastIntentWhenOldRenderReturns()
    {
        var f = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(f.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.Render.BeforeReturn = async _ => { entered.TrySetResult(); await release.Task; };
        var first = preview.SelectVariantAsync(DocumentViewerContentTests.Image(11).Key);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1));
        var last = preview.SelectVariantAsync(DocumentViewerContentTests.Image(12).Key);
        Assert.Equal(DocumentViewerContentTests.Image(12).Key, preview.RequestedVariant);
        release.TrySetResult(); await Task.WhenAll(first, last).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DocumentViewerContentTests.Image(12).Key, preview.SelectedVariant);
        Assert.NotNull(preview.Frame); Assert.Equal(preview.SelectedVariant, preview.RequestedVariant);
    }

    [Fact]
    public async Task RejectedLatestGuardRestoresAcceptedIdentityWithoutInstallingRejectedPixels()
    {
        var f = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(f.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var frame = preview.Frame; var guard = new Guard(); guard.Release.TrySetResult(false); preview.ConfigureTransitionGuard(guard);
        await preview.SelectVariantAsync(DocumentViewerContentTests.Image(11).Key);
        Assert.Equal(DocumentViewerContentTests.Image(10).Key, preview.RequestedVariant); Assert.Same(frame, preview.Frame);
    }

    [Fact]
    public async Task ExplicitPageSelectionAfterErrorUsesMetadataBoundsWithoutReturningToOldSelection()
    {
        var f = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(f.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        f.Render.BeforeReturn = _ => throw new IOException("Synthetic page failure"); await preview.GoToPageAsync("2");
        Assert.Null(preview.Frame); Assert.Equal(1, preview.NavigationPageIndex);
        f.Render.BeforeReturn = null; await preview.GoToPageAsync("3");
        Assert.Equal(2, preview.NavigationPageIndex); Assert.Equal(2, preview.PageIndex); Assert.NotNull(preview.Frame);
    }

    private sealed class Guard : IContentTransitionGuard
    {
        internal readonly TaskCompletionSource<bool> Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<bool> CanLeaveAsync(ContentVariantTransition request, CancellationToken token) => Release.Task;
    }
}
