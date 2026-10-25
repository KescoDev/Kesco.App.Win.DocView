using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentEditingRemainderFenceTests
{
    [Theory]
    [InlineData(EditingRemainderReplacementOutcome.ProvenNoWrite, false)]
    [InlineData(EditingRemainderReplacementOutcome.ContentConfirmed, false)]
    [InlineData(EditingRemainderReplacementOutcome.OutcomeUnknown, false)]
    [InlineData(EditingRemainderReplacementOutcome.OutcomeUnknown, true)]
    public async Task LiveSourceIsFrozenWithoutClosingOrCheckpointingAndObservedOutcomeControlsAdmission(
        EditingRemainderReplacementOutcome outcome, bool implicitDispose)
    {
        var fixture = new EditingFixture();
        await using var registry = Registry(fixture);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var first = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var graph = (await owner.ExecuteAsync(new RotateEditingPages([first.Pages[0].Id], 1), default)).State!.Graph;
        var access = await Access(fixture);
        var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, access);
        await using var reservation = await registry.ReserveCapturedRemainderReplacementAsync(source, access, default);
        Assert.Equal(EditingRequestOutcome.Busy, (await owner.ExecuteAsync(new UndoEditing(), default)).Outcome);
        Assert.Equal(EditingRequestOutcome.Busy, (await registry.CloseAsync(key, graph.Revision, true, default)).Outcome);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveCapturedRemainderReplacementAsync(source, access, default));
        await Assert.ThrowsAsync<DocumentContentException>(() => registry.GetOrOpenAsync(key, default));
        await using (var output = new EditingDownloadPreparation(source, new(graph.Format, [], [])))
            Assert.Equal(DocumentSaveIssue.Busy, (await Assert.ThrowsAsync<DocumentSaveOperationException>(() => output.PrepareAsync(registry, default))).Issue);
        var rendered = await owner.ExecuteAsync(new RenderEditingPage(graph.Pages[0].Id, graph.Revision, 50, 50), default);
        Assert.NotNull(rendered.Rendered);
        Assert.Equal(graph, (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph);
        Assert.Single(fixture.Leases); Assert.False(fixture.Leases[0].Disposed);
        if (implicitDispose) await reservation.DisposeAsync(); else await reservation.FinishAsync(outcome);
        await reservation.DisposeAsync();
        var finished = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        Assert.Equal(graph, finished.Graph); Assert.True(finished.Graph.IsDirty); Assert.False(fixture.Leases[0].Disposed);
        Assert.Equal(outcome == EditingRemainderReplacementOutcome.ProvenNoWrite ? DocumentEditingAvailability.Available : DocumentEditingAvailability.Conflict,
            finished.Availability);
        var next = await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default);
        Assert.Equal(outcome == EditingRemainderReplacementOutcome.ProvenNoWrite ? EditingRequestOutcome.Applied : EditingRequestOutcome.Unavailable, next.Outcome);
        if (outcome != EditingRemainderReplacementOutcome.ProvenNoWrite)
        {
            // Metadata deliberately remains unchanged: delayed native effects cannot resurrect the draft.
            Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new RevalidateEditing(), default)).Outcome);
            Assert.Equal(EditingRequestOutcome.Unavailable, (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default)).Outcome);
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveCapturedRemainderReplacementAsync(source, access, default));
            await using var output = new EditingDownloadPreparation(source, new(graph.Format, [], []));
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => output.PrepareAsync(registry, default));
            Assert.Equal(graph, (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph);
            Assert.Equal(EditingRequestOutcome.DraftDecisionRequired,
                (await registry.CloseAsync(key, graph.Revision, false, default)).Outcome);
        }
        Assert.Equal(EditingRequestOutcome.Closed,
            (await registry.CloseAsync(key, next.State!.Graph.Revision, true, default)).Outcome);
    }

    [Fact]
    public async Task NewerEditsAndDifferentDraftAreRefusedBeforeFreezeAndDoNotLeaveWriteMarkers()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var original = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var access = await Access(fixture);
        var source = new EditingDocumentSaveSource(owner.DraftId, original.Revision, access);
        var later = (await owner.ExecuteAsync(new RotateEditingPages([original.Pages[0].Id], 1), default)).State!.Graph;
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveCapturedRemainderReplacementAsync(source, access, default));
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => registry.ReserveCapturedRemainderReplacementAsync(source with { DraftId = Guid.NewGuid(), GraphRevision = later.Revision }, access, default));
        Assert.Same(owner, (await registry.GetOrOpenAsync(key, default)).Owner);
        var next = await owner.ExecuteAsync(new RotateEditingPages([original.Pages[0].Id], 1), default);
        Assert.Equal(EditingRequestOutcome.Applied, next.Outcome);
        await registry.CloseAsync(key, next.State!.Graph.Revision, true, default);
    }

    [Fact]
    public async Task ExplicitReviewedRequisitesCanDifferButNoWriteStillCannotReauthorizeOldDraft()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var old = await Access(fixture);
        var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, old);
        fixture.Properties.Current = fixture.Properties.Current! with { Values = fixture.Properties.Current!.Values with { Description = "reviewed change" } };
        var current = await Access(fixture);
        Assert.False(old.Properties.HasSameRevision(current.Properties));
        await using var reservation = await registry.ReserveCapturedRemainderReplacementAsync(source, current, default);
        await reservation.FinishAsync(EditingRemainderReplacementOutcome.ProvenNoWrite);
        var after = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        Assert.Equal(DocumentEditingAvailability.Conflict, after.Availability); Assert.Equal(graph, after.Graph);
        Assert.False(fixture.Leases[0].Disposed);
        await registry.CloseAsync(key, graph.Revision, true, default);
    }

    [Fact]
    public async Task AbsentOwnerIsReservedAtomicallyWithoutOpeningOrCopyingIt()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture);
        var access = await Access(fixture); var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var source = new EditingDocumentSaveSource(Guid.NewGuid(), 0, access);
        await using var reservation = await registry.ReserveCapturedRemainderReplacementAsync(source, access, default);
        Assert.Equal(0, fixture.SourceCalls);
        await Assert.ThrowsAsync<DocumentContentException>(() => registry.GetOrOpenAsync(key, default));
        await reservation.FinishAsync(EditingRemainderReplacementOutcome.ProvenNoWrite);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        Assert.Equal(1, fixture.SourceCalls);
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        await registry.CloseAsync(key, graph.Revision, false, default);
    }

    [Fact]
    public async Task CancelDuringFreshBeginRecheckLeavesOriginalOwnerEditableAndUnreserved()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var access = await Access(fixture); var source = new EditingDocumentSaveSource(owner.DraftId, graph.Revision, access);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        fixture.Properties.BeforeRead = async ct => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, ct); };
        using var cancellation = new CancellationTokenSource();
        var starting = registry.ReserveCapturedRemainderReplacementAsync(source, access, cancellation.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => starting);
        fixture.Properties.BeforeRead = null;
        var next = await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default);
        Assert.Equal(EditingRequestOutcome.Applied, next.Outcome);
        Assert.Same(owner, (await registry.GetOrOpenAsync(key, default)).Owner);
        await registry.CloseAsync(key, next.State!.Graph.Revision, true, default);
    }

    private static DocumentEditingOwnerRegistry Registry(EditingFixture fixture) => new(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
    private static async Task<DocumentEditingAccess> Access(EditingFixture fixture) => (await new DocumentEditingAccessService(
        DocumentPropertyServiceTests.Service(fixture.Properties), fixture.Content, NullLogger<DocumentEditingAccessService>.Instance)
        .ReadAsync(fixture.Origin, fixture.Image, default)).Access!;
}
