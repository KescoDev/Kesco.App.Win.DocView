using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class SignatureOverlayRefresh57Tests
{
    [Fact]
    public async Task ConfirmedRemovalRecomposesDisplayedFrameWithoutChangingThumbnailFramesOrViewport()
    {
        var content = new DocumentViewerContentTests.Fixture();
        await using var fixture = new DocumentActionViewModelTests.Fixture();
        var review = fixture.SignatureStore.Current;
        var stamp = DocumentPropertyRulesTests.Signature(100) with { Id = 71, StampId = 1, Page = 2, X = 0, Y = 0, Zoom = 100 };
        var other = DocumentPropertyRulesTests.Signature(0) with { Id = 72 };
        fixture.SignatureStore.Current = review with { Scope = new(DocumentViewerContentTests.Scope, 1, 10),
            Properties = review.Properties with { Signatures = [stamp, other] },
            Rows = [new(71, 1, 1, stamp.SignedAt, DocumentSignatureKind.Stamp, "Stamp", "", "", true),
                    new(72, 1, 1, other.SignedAt, DocumentSignatureKind.Primary, "Other", "", "", true)] };
        var overlay = new Overlay(() => fixture.SignatureStore.Current.Properties.Signatures.Any(s => s.Id == 71));
        var catalog = new DocumentContentCatalog(content.Store, content.Store, content.Render, NullLogger<DocumentContentCatalog>.Instance, overlays: overlay);
        await using var preview = new PreviewViewModel(catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        await preview.GoToPageAsync("2"); preview.CaptureScroll(new(.3, .4));
        await preview.LoadThumbnailsAsync([0, 1, 2]);
        var thumbnailFrames = preview.Thumbnails!.Visible.Select(r => r.Frame).ToArray();
        long thumbnailDecodes = preview.Thumbnails.DecodeCount, loads = preview.Thumbnails.ImageLoadCount;
        var before = preview.Frame;
        await using var signatures = fixture.Signatures();
        await signatures.LoadCommand.ExecuteAsync();
        SignatureRefreshEventArgs57? invalidation = null;
        signatures.RefreshRequested += (_, args) => invalidation = Assert.IsType<SignatureRefreshEventArgs57>(args);
        await signatures.RemoveCommand.ExecuteAsync(71);
        Assert.True(invalidation!.Committed); Assert.True(invalidation.Removal);
        Assert.Equal(1, fixture.SignatureStore.Removes);
        Assert.True(await preview.RefreshOverlaysAsync(invalidation.Scope));
        Assert.Equal(255, before!.Pixels[0]); Assert.Equal(0, preview.Frame!.Pixels[0]);
        Assert.Contains(signatures.Snapshot!.Rows, r => r.Id == 72); Assert.DoesNotContain(signatures.Snapshot.Rows, r => r.Id == 71);
        Assert.Equal(1, preview.PageIndex); Assert.Equal(1600, preview.Resolution); Assert.Equal(new(.3, .4), preview.ScrollPosition);
        Assert.Equal(DocumentViewerContentTests.Image(), preview.SelectedImage);
        Assert.Equal(thumbnailDecodes, preview.Thumbnails.DecodeCount); Assert.Equal(loads, preview.Thumbnails.ImageLoadCount);
        Assert.All(thumbnailFrames.Zip(preview.Thumbnails.Visible), p => Assert.Same(p.First, p.Second.Frame));
    }

    [Fact]
    public async Task SourceSwitchRejectsLateOverlayFrameAndPostCommitRenderErrorIsSeparate()
    {
        var content = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(content.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        content.Render.BeforeReturn = async _ => { entered.TrySetResult(); await release.Task; };
        var refresh = preview.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope, 1, 10));
        await entered.Task; preview.Clear(); release.TrySetResult();
        Assert.False(await refresh); Assert.Null(preview.Frame); Assert.Null(preview.SelectedVariant);
        content.Render.BeforeReturn = null;
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        content.Render.BeforeReturn = _ => throw new IOException("Controlled post-commit refresh failure");
        Assert.False(await preview.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope, 1, 10)));
        Assert.Contains("обновление изображения не удалось", preview.Status);
    }

    [Fact]
    public async Task UncertainMutationDoesNotEmitConfirmedOverlayAuthority()
    {
        await using var fixture = new DocumentActionViewModelTests.Fixture();
        var row = DocumentPropertyRulesTests.Signature(0) with { Id = 71 };
        fixture.SignatureStore.Current = fixture.SignatureStore.Current with {
            Properties = fixture.SignatureStore.Current.Properties with { Signatures = [row] },
            Rows = [new(71, 1, 1, row.SignedAt, DocumentSignatureKind.Primary, "", "", "", true)] };
        fixture.SignatureStore.RemoveFailure = new("Controlled uncertain removal", true);
        await using var model = fixture.Signatures(); await model.LoadCommand.ExecuteAsync();
        SignatureRefreshEventArgs57? signal = null;
        model.RefreshRequested += (_, args) => signal = Assert.IsType<SignatureRefreshEventArgs57>(args);
        await model.RemoveCommand.ExecuteAsync(71);
        Assert.False(signal!.Committed); Assert.Equal(DocumentSignatureEditorState.Uncertain, model.State);
        Assert.Single(model.Snapshot!.Rows); Assert.Equal(1, fixture.SignatureStore.Removes);
    }
    [Fact]
    public async Task SamePageRenditionSupersedingRefreshDoesNotClaimRetainedFrameAsPublished()
    {
        var content = new DocumentViewerContentTests.Fixture(); await using var preview = new PreviewViewModel(content.Catalog);
        await preview.SelectContextAsync(DocumentViewerContentTests.Scope, DocumentViewerContentTests.Details());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        content.Render.BeforeReturn = async _ => { if (Interlocked.Increment(ref calls) == 1) { entered.TrySetResult(); await release.Task; } };
        var refresh = preview.RefreshOverlaysAsync(new(DocumentViewerContentTests.Scope, 1, 10));
        await entered.Task;
        var rotation = preview.RotateAsync();
        release.TrySetResult();
        Assert.False(await refresh); await rotation;
        Assert.Equal(0, preview.OverlayRevision); Assert.Equal(0, preview.PageIndex); Assert.NotNull(preview.Frame);
    }
    private sealed class Overlay(Func<bool> stamp) : IDocumentPageOverlayComposer, IDocumentImageDisplayOverlayLoader
    {
        public Task<IDocumentImageDisplayOverlays> LoadDisplayOverlaysAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
            => Task.FromResult<IDocumentImageDisplayOverlays>(new Snapshot(stamp()));
        private sealed class Snapshot(bool stamp) : IDocumentImageDisplayOverlays
        {
            public long EncodedBytes => 0;
            public Task<PageFrame> ComposeAsync(int page,int view,int stored,PageFrame frame,CancellationToken token)
            { token.ThrowIfCancellationRequested(); return Task.FromResult(frame with { Pixels = [(byte)(stamp ? 255 : 0),0,0,255] }); }
        }
        public Task<PageFrame> ComposeAsync(DocumentReadContext context, DocumentImageMetadata expected, int page,
            int view, int stored, PageFrame frame, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(frame with { Pixels = [(byte)(stamp() ? 255 : 0), 0, 0, 255] }); }
    }
}
