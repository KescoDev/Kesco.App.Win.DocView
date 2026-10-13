using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Domain;

namespace DocView.Tests;

public sealed class DocumentEditingSessionTests
{
    [Fact]
    public async Task ThumbnailSessionChecksAckBeforeCacheAndPreservesQueueAfterRefusal()
    {
        var fixture = new EditingFixture { CacheSourceCurrent = true, WrongThumbnailAck = true };
        await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        var request = new RenderEditingPage(state.Pages[0].Id, state.Revision, 240, 320, Purpose: DocumentRenderPurpose.Thumbnail);
        var bad = await owner.ExecuteAsync(request, default); Assert.Equal(EditingRequestOutcome.Failed, bad.Outcome); Assert.Null(bad.Rendered);
        fixture.WrongThumbnailAck = false; var good = await owner.ExecuteAsync(request, default);
        Assert.Equal(PageRenderPurpose.Thumbnail, good.Rendered!.Frame.Purpose); Assert.Equal(2, fixture.RenderCalls);
        Assert.Same(good.Rendered.Frame, (await owner.ExecuteAsync(request, default)).Rendered!.Frame); Assert.Equal(2, fixture.RenderCalls);
    }

    [Fact]
    public async Task ThumbnailSessionCacheRetainsPhysicalPageAndExplicitRevalidationClearsRevokedAuthority()
    {
        var fixture = new EditingFixture { CacheSourceCurrent = true }; await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        Guid page = state.Pages[0].Id, other = state.Pages[1].Id;
        async Task<EditingRequestResult> Thumbnail(bool force = false) { var current = await EditingFixture.State(owner); return await owner.ExecuteAsync(new RenderEditingPage(page, current.Revision, 240, 320, new(), DocumentRenderPurpose.Thumbnail) { ForceRefresh = force }, default); }
        var frame = (await Thumbnail()).Rendered!.Frame;
        await owner.ExecuteAsync(new ShiftEditingPage(page, 1), default); Assert.Same(frame, (await Thumbnail()).Rendered!.Frame);
        await owner.ExecuteAsync(new RotateEditingPages([other], 1), default); Assert.Same(frame, (await Thumbnail()).Rendered!.Frame); Assert.Equal(1, fixture.RenderCalls);
        await owner.ExecuteAsync(new RotateEditingPages([page], 1), default); Assert.NotSame(frame, (await Thumbnail()).Rendered!.Frame); Assert.Equal(2, fixture.RenderCalls);
        await Thumbnail(true); Assert.Equal(3, fixture.RenderCalls);
        fixture.Properties.Denied = true;
        Assert.NotNull((await Thumbnail()).Rendered); // No implicit per-thumbnail polling.
        Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new RevalidateEditing(), default)).Outcome);
        var refused = await Thumbnail(); Assert.Null(refused.Rendered); Assert.Equal(EditingRequestOutcome.Unavailable, refused.Outcome); Assert.Equal(3, fixture.RenderCalls);
    }

    [Fact]
    public async Task DeniedSourceDoesNotPrepareAWorkingCopy()
    {
        var fixture = new EditingFixture(); fixture.Properties.Denied = true;
        var result = await fixture.Factory.OpenAsync(fixture.Origin, fixture.Image, default);
        Assert.Equal(DocumentEditingAvailability.Denied, result.Availability); Assert.Null(result.Session); Assert.Equal(0, fixture.SourceCalls);
    }

    [Fact]
    public async Task PermissionRevokedDuringSourceCopyReleasesUntransferredLease()
    {
        var fixture = new EditingFixture(); fixture.BeforeSource = _ => { fixture.Properties.Denied = true; return Task.CompletedTask; };
        var result = await fixture.Factory.OpenAsync(fixture.Origin, fixture.Image, default);
        Assert.Equal(DocumentEditingAvailability.Denied, result.Availability); Assert.Null(result.Session);
        Assert.Equal(1, Assert.Single(fixture.Leases).Disposals); Assert.Equal(0, fixture.Properties.Saves);
    }

    [Theory]
    [InlineData((byte)0)]
    [InlineData((byte)100)]
    [InlineData((byte)101)]
    public async Task EveryImageSignatureBlocksPhysicalEditing(byte kind)
    {
        var fixture = new EditingFixture();
        fixture.Properties.Current = fixture.Properties.Current! with
        { Signatures = [DocumentPropertyRulesTests.Signature(kind) with { ImageId = fixture.Image.ImageId }] };
        var opened = await fixture.Factory.OpenAsync(fixture.Origin, fixture.Image, default);
        Assert.NotEqual(DocumentEditingAvailability.Available, opened.Availability); Assert.Null(opened.Session); Assert.Equal(0, fixture.SourceCalls);
    }

    [Fact]
    public async Task ChangedDocumentFactsFreezeDirtyDraftWithoutLosingIt()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var original = await EditingFixture.State(owner);
        Assert.Equal(EditingRequestOutcome.Applied, (await owner.ExecuteAsync(new RotateEditingPages([original.Pages[0].Id], 1), default)).Outcome);
        fixture.Properties.Current = fixture.Properties.Current! with { Values = fixture.Properties.Current!.Values with { Description = "other session" } };
        var refused = await owner.ExecuteAsync(new DeleteEditingPages([original.Pages[0].Id]), default);
        Assert.Equal(EditingRequestOutcome.Unavailable, refused.Outcome); Assert.Equal(DocumentEditingAvailability.Conflict, refused.State!.Availability);
        Assert.True(refused.State.Graph.IsDirty); Assert.True(refused.State.Graph.Pages[0].IsIncluded); Assert.Equal(1, refused.State.Graph.Pages[0].Transform.QuarterTurns);
        Assert.False(fixture.Leases[0].Disposed); Assert.Equal(0, fixture.Properties.Saves);
    }

    [Fact]
    public async Task StaleCapturedCropCannotOverwriteNewerAction()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var original = await EditingFixture.State(owner);
        await owner.ExecuteAsync(new FlipEditingPagesHorizontal([original.Pages[0].Id]), default);
        var refused = await owner.ExecuteAsync(new CropEditingPage(original.Pages[0].Id, original.Revision, new(1, 1, 20, 20)), default);
        Assert.Equal(EditingRequestOutcome.StateChanged, refused.Outcome); Assert.Equal(original.Pages[0].Crop, refused.State!.Graph.Pages[0].Crop);
        Assert.True(refused.State.Graph.Pages[0].Transform.FlipX);
    }

    [Fact]
    public async Task ExplicitRevocationRefreshClearsLoadedDisplayAndPreventsFurtherPixels()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var original = await EditingFixture.State(owner);
        fixture.AfterRender = () => { fixture.Properties.Denied = true; return Task.CompletedTask; };
        var rendered = await owner.ExecuteAsync(new RenderEditingPage(original.Pages[0].Id, original.Revision, 100, 100), default);
        Assert.Equal(EditingRequestOutcome.Unchanged, rendered.Outcome); Assert.NotNull(rendered.Rendered);
        var revoked = await owner.ExecuteAsync(new RevalidateEditing(), default);
        Assert.Equal(DocumentEditingAvailability.Denied, revoked.State!.Availability);
        var refused = await owner.ExecuteAsync(new RenderEditingPage(original.Pages[0].Id, original.Revision,100,100),default);
        Assert.Equal(EditingRequestOutcome.Unavailable, refused.Outcome); Assert.Null(refused.Rendered); Assert.Equal(1, fixture.RenderCalls);
    }

    [Fact]
    public async Task FullPageCacheStaysOffAndMetadataReadsNeverRender()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        Assert.Equal(0, fixture.RenderCalls); Assert.Equal(0, fixture.AnnotationCalls);
        var request = new RenderEditingPage(state.Pages[0].Id, state.Revision, 100, 100);
        Assert.NotNull((await owner.ExecuteAsync(request, default)).Rendered); Assert.NotNull((await owner.ExecuteAsync(request, default)).Rendered);
        Assert.Equal(2, fixture.RenderCalls);
    }

    [Fact]
    public async Task ImportUndoKeepsLeaseForRedoButBranchChangeRetiresIt()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        var imported = await owner.ExecuteAsync(new InsertEditingPages(new(Guid.NewGuid()), []), default);
        Assert.Equal(EditingRequestOutcome.Applied, imported.Outcome); Assert.Equal(4, imported.State!.Graph.Pages.Length);
        var lease = fixture.Leases[1]; await owner.ExecuteAsync(new UndoEditing(), default); Assert.False(lease.Disposed);
        await owner.ExecuteAsync(new RotateEditingPages([state.Pages[0].Id], 1), default);
        Assert.Equal(1, lease.Disposals); Assert.False(fixture.Leases[0].Disposed);
    }

    [Fact]
    public async Task CancelledQueuedMutationNeverAppliesAndDoesNotCancelActiveRender()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.BeforeRender = async ct => { entered.TrySetResult(); await release.Task.WaitAsync(ct); };
        var active = owner.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 100, 100), default);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); using var cancellation = new CancellationTokenSource();
            var queued = owner.ExecuteAsync(new DeleteEditingPages([state.Pages[0].Id]), cancellation.Token); cancellation.Cancel();
            Assert.False(active.IsCompleted); release.SetResult();
            Assert.Equal(EditingRequestOutcome.Unchanged, (await active.WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
            Assert.Equal(EditingRequestOutcome.Cancelled, (await queued.WaitAsync(TimeSpan.FromSeconds(5))).Outcome);
            Assert.True((await EditingFixture.State(owner)).Pages[0].IsIncluded);
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task ImportRevocationDisposesOnlyTheRejectedImportAndPreservesDraft()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var original = await EditingFixture.State(owner);
        await owner.ExecuteAsync(new RotateEditingPages([original.Pages[0].Id], 1), default);
        fixture.BeforeImport = _ => { fixture.Properties.Denied = true; return Task.CompletedTask; };
        var result = await owner.ExecuteAsync(new InsertEditingPages(new(Guid.NewGuid()), []), default);
        Assert.Equal(EditingRequestOutcome.Unavailable, result.Outcome); Assert.Equal(2, result.State!.Graph.Pages.Length);
        Assert.True(result.State.Graph.IsDirty); Assert.Equal(1, fixture.Leases[1].Disposals); Assert.False(fixture.Leases[0].Disposed);
    }

    [Fact]
    public async Task TimedOutRenderingDoesNotPoisonOwnerOrMutateItsGraph()
    {
        var fixture = new EditingFixture(TimeSpan.FromMilliseconds(100)); await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        fixture.BeforeRender = ct => Task.Delay(Timeout.InfiniteTimeSpan, ct);
        var request = new RenderEditingPage(state.Pages[0].Id, state.Revision, 100, 100);
        var expired = await owner.ExecuteAsync(request, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(EditingRequestOutcome.TimedOut, expired.Outcome); Assert.Null(expired.Rendered); Assert.False(expired.State!.Graph.IsDirty);
        fixture.BeforeRender = null;
        var recovered = await owner.ExecuteAsync(request, default).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(EditingRequestOutcome.Unchanged, recovered.Outcome); Assert.NotNull(recovered.Rendered); Assert.Equal(state.Revision, recovered.State!.Graph.Revision);
    }

    [Fact]
    public async Task QueueOverflowReturnsBusyAndAcceptedRequestsKeepTheirOrder()
    {
        var fixture = new EditingFixture(); await using var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.BeforeRender = async ct => { entered.TrySetResult(); await release.Task.WaitAsync(ct); };
        var active = owner.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 100, 100), default);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var accepted = Enumerable.Range(0, DocumentEditingSession.QueueCapacity).Select(_ => owner.ExecuteAsync(new RotateEditingPages([state.Pages[0].Id], 1), default)).ToArray();
            Assert.Equal(EditingRequestOutcome.Busy, (await owner.ExecuteAsync(new DeleteEditingPages([state.Pages[0].Id]), default)).Outcome);
            release.SetResult(); await active.WaitAsync(TimeSpan.FromSeconds(5));
            var results = await Task.WhenAll(accepted).WaitAsync(TimeSpan.FromSeconds(5));
            Assert.All(results, result => Assert.Equal(EditingRequestOutcome.Applied, result.Outcome));
            Assert.Equal(Enumerable.Range(1, DocumentEditingSession.QueueCapacity).Select(value => (long)value), results.Select(result => result.State!.Graph.Revision));
        }
        finally { release.TrySetResult(); }
    }

    [Fact]
    public async Task ShutdownCancelsActiveWorkCompletesQueuedTasksAndDisposesLeaseOnce()
    {
        var fixture = new EditingFixture(); var owner = await fixture.OpenAsync(); var state = await EditingFixture.State(owner);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.BeforeRender = async ct => { entered.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, ct); };
        var active = owner.ExecuteAsync(new RenderEditingPage(state.Pages[0].Id, state.Revision, 100, 100), default);
        try
        {
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5)); var queued = owner.ExecuteAsync(new DeleteEditingPages([state.Pages[0].Id]), default);
            await owner.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(EditingRequestOutcome.Closed, (await active).Outcome); Assert.Equal(EditingRequestOutcome.Closed, (await queued).Outcome);
            Assert.Equal(1, Assert.Single(fixture.Leases).Disposals);
            Assert.Equal(EditingRequestOutcome.Closed, (await owner.ExecuteAsync(new ReadEditingState(), default)).Outcome);
        }
        finally { await owner.DisposeAsync(); }
    }
}
