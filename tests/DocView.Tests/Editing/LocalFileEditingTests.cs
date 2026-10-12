using DocView.Application;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class LocalFileEditingTests
{
    private static Task<LocalDocumentEditingOwner> Open(EditingFixture fixture, EditingFixture.Lease source,
        Func<CancellationToken, Task<DocumentEditingAvailability>>? recheck = null) => LocalDocumentEditingOwner.OpenAsync(
            Guid.NewGuid(), source, recheck ?? (_ => Task.FromResult(DocumentEditingAvailability.Available)),
            fixture, fixture, fixture, fixture, NullLogger<DocumentEditingSession>.Instance, default);

    [Fact]
    public async Task LocalDraftRefusesImplicitDiscardAndReleasesItsLeaseOnExplicitClose()
    {
        var fixture = new EditingFixture(); var source = new EditingFixture.Lease();
        await using var owner = await Open(fixture, source);
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        await owner.ExecuteAsync(new RotateEditingPages([state.Graph.Pages[0].Id], 1), default);
        state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        Assert.True(state.Graph.IsDirty);
        Assert.False(await owner.CloseAsync(state.Graph.Revision, false, default)); Assert.False(source.Disposed);
        Assert.True(await owner.CloseAsync(state.Graph.Revision, true, default)); Assert.True(source.Disposed);
        Assert.Equal(1, source.Disposals);
    }

    [Fact]
    public async Task CancelPreservesLocalDraftAndStaleDiscardDoesNotCloseLaterRevision()
    {
        var fixture = new EditingFixture(); var source = new EditingFixture.Lease();
        await using var owner = await Open(fixture, source);
        var initial = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id], 1), default);
        var choice = EditingDraftChoice.Cancel; bool mutateDuringReview = false;
        var view = new LocalEditorViewLifetime(owner, new Interaction(async (review, token) =>
        {
            Assert.False(review.CanSave); Assert.Null(review.Key);
            if (mutateDuringReview) await owner.ExecuteAsync(new RotateEditingPages([initial.Pages[0].Id], 1), token);
            return choice;
        }));
        Assert.Null(view.ArchiveKey); Assert.Null(view.Acquisition);
        Assert.False((await view.PrepareLeaveAsync(EditingLeaveReason.Navigation, default)).Allowed);
        Assert.False(view.IsReleased); Assert.False(source.Disposed);
        choice = EditingDraftChoice.Discard; mutateDuringReview = true;
        Assert.False((await view.PrepareLeaveAsync(EditingLeaveReason.Navigation, default)).Allowed);
        Assert.False(source.Disposed);
        mutateDuringReview = false;
        Assert.True((await view.PrepareLeaveAsync(EditingLeaveReason.WindowClose, default)).Allowed);
        Assert.True(source.Disposed); await view.Subscription.DisposeAsync(); await view.DisposeAsync();
    }

    [Theory]
    [InlineData(DocumentEditingAvailability.Conflict)]
    [InlineData(DocumentEditingAvailability.Denied)]
    public async Task ChangedOrInaccessibleLocalSourceFreezesEditsButAllowsOwnedCleanClose(DocumentEditingAvailability unavailable)
    {
        var fixture = new EditingFixture(); var source = new EditingFixture.Lease();
        var current = DocumentEditingAvailability.Available;
        await using var owner = await Open(fixture, source, _ => Task.FromResult(current));
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        current = unavailable;
        var mutation = await owner.ExecuteAsync(new RotateEditingPages([state.Pages[0].Id], 1), default);
        Assert.Equal(unavailable, mutation.State!.Availability); Assert.False(mutation.State.Graph.IsDirty);
        Assert.True(await owner.CloseAsync(mutation.State.Graph.Revision, false, default)); Assert.True(source.Disposed);
    }

    private sealed class Interaction(Func<EditingDraftReview, CancellationToken, Task<EditingDraftChoice>> review) : IEditingDraftInteraction
    { public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview request, CancellationToken token) => review(request, token); }
}
