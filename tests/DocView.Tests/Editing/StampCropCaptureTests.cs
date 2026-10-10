using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class StampCropCaptureTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PixelReadUsesLegacyPdfGridAndFreshPostRenderAuthorityWithoutDirtyOrOutputMutation(bool deletedDuringRender)
    {
        var data = new EditingFixture { StampGrid = true }; var key = new DocumentEditingOwnerKey(data.Origin, data.Image);
        await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(data.Properties), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await access.ReadAsync(data.Origin, data.Image, default)).Access!;
        var capture = new DocumentStampCropCapture(new(owner.DraftId, state.Revision, baseline), state.Pages[0].Id, new(0, 0, 10, 20));
        if (deletedDuringRender) data.AfterRender = () => { data.Content.Set(new(1, 10, false, [])); return Task.CompletedTask; };
        if (deletedDuringRender) await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReadStampCropAsync(capture, true, default));
        else
        {
            var bmp = await registry.ReadStampCropAsync(capture, true, default);
            Assert.Equal(54 + 28 * 56 * 4, bmp.Length); Assert.Equal((28, 56, 200d, 200d), data.EncodedStampGrid!.Value);
        }
        Assert.Equal(1, data.RenderCalls);
        // A finished BMP may be encoded before the final authority read; it must never escape after revocation.
        Assert.Equal(1, data.StampEncodes);
        var after = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.Equal(state.Revision, after.Revision); Assert.False(after.IsDirty); Assert.Equal(1, data.SourceCalls);
        await registry.CloseAsync(key, after.Revision, true, default);
    }
    [Theory]
    [InlineData("current")]
    [InlineData("stale")]
    [InlineData("wrong-draft")]
    [InlineData("wrong-page")]
    [InlineData("outside")]
    [InlineData("cancel")]
    public async Task QueueChecksExactPublishedSourceWithoutReopeningOrDirtying(string change)
    {
        var data = new EditingFixture(); var key = new DocumentEditingOwnerKey(data.Origin, data.Image);
        await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(data.Properties), data.Content, NullLogger<DocumentEditingAccessService>.Instance);
        var baseline = (await access.ReadAsync(data.Origin, data.Image, default)).Access!;
        var capture = new DocumentStampCropCapture(new(owner.DraftId, state.Revision, baseline), state.Pages[0].Id, new(0, 0, 10, 10));
        if (change == "stale") capture = capture with { Source = capture.Source with { GraphRevision = state.Revision + 1 } };
        if (change == "wrong-draft") capture = capture with { Source = capture.Source with { DraftId = Guid.NewGuid() } };
        if (change == "wrong-page") capture = capture with { Page = Guid.NewGuid() };
        if (change == "outside") capture = capture with { Bounds = new(-1, -1, 9999, 9999) };
        using var cancellation = new CancellationTokenSource(); if (change == "cancel") cancellation.Cancel();
        if (change == "current") Assert.Empty(await registry.ReadStampCropAsync(capture, false, cancellation.Token));
        else if (change == "cancel") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => registry.ReadStampCropAsync(capture, false, cancellation.Token));
        else await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReadStampCropAsync(capture, false, cancellation.Token));
        var after = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.Equal(state.Revision, after.Revision); Assert.False(after.IsDirty); Assert.Equal(1, data.SourceCalls); Assert.Equal(0, data.RenderCalls);
        var closed = await registry.CloseAsync(key, after.Revision, false, default); Assert.Equal(EditingRequestOutcome.Closed, closed.Outcome);
    }
}
