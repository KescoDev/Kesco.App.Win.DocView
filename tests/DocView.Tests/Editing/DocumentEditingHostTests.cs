using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentEditingHostTests
{
    [Fact]
    public async Task ConcurrentOpeningsShareExactlyOnePreparedSourceAndOwner()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture); var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owners = await Task.WhenAll(registry.GetOrOpenAsync(key, default), registry.GetOrOpenAsync(key, default)).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Same(owners[0].Owner, owners[1].Owner); Assert.Equal(1, fixture.SourceCalls); Assert.Single(fixture.Leases);
        await Assert.ThrowsAsync<DocumentContentException>(() => registry.GetOrOpenAsync(key with { Origin = new WorkDocumentContext(new(1)) }, default));
        await Assert.ThrowsAsync<DocumentContentException>(() => registry.GetOrOpenAsync(key with { Image = fixture.Image with { Bytes = 2000 } }, default));
        Assert.Equal(1, fixture.SourceCalls);
    }

    [Fact]
    public async Task DirtyOwnerCloseRequiresExplicitCurrentRevision()
    {
        var fixture = new EditingFixture(); await using var registry = Registry(fixture); var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Image);
        var owner = (await registry.GetOrOpenAsync(key, default)).Owner!;
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        var changed = await owner.ExecuteAsync(new RotateEditingPages([state.Pages[0].Id], 1), default);
        try
        {
            Assert.Equal(EditingRequestOutcome.DraftDecisionRequired, (await registry.CloseAsync(key, changed.State!.Graph.Revision, false, default)).Outcome);
            Assert.Equal(EditingRequestOutcome.StateChanged, (await registry.CloseAsync(key, state.Revision, true, default)).Outcome);
            Assert.False(fixture.Leases[0].Disposed);
        }
        finally
        {
            var current = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            Assert.Equal(EditingRequestOutcome.Closed, (await registry.CloseAsync(key, current.Revision, true, default)).Outcome);
        }
        Assert.Equal(1, fixture.Leases[0].Disposals);
    }

    [Fact]
    public async Task ClosingOneOfTwoViewsNeverPromptsOrDiscardsTheirCommonDirtyDraft()
    {
        await using var fixture = new HostFixture();
        var first = await fixture.Open(); var second = await fixture.Open(); await Dirty(first.Owner);
        Assert.Same(first.Owner, second.Owner);
        Assert.True((await first.PrepareLeaveAsync(EditingLeaveReason.WindowClose, default)).Allowed);
        Assert.True(first.IsReleased); Assert.False(second.IsReleased); Assert.Equal(0, fixture.Prompt.Calls);
        var state = (await second.Owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.True(state.IsDirty); Assert.False(fixture.Data.Leases[0].Disposed);
        await first.DisposeAsync();
    }

    [Theory]
    [InlineData(EditingDraftChoice.Cancel)]
    [InlineData(EditingDraftChoice.Save)]
    public async Task CancelAndUnavailableSaveKeepLastViewAndDraft(EditingDraftChoice choice)
    {
        await using var fixture = new HostFixture(); var view = await fixture.Open(); await Dirty(view.Owner);
        fixture.Prompt.Choice = choice;
        var decision = await view.PrepareLeaveAsync(EditingLeaveReason.Navigation, default);
        Assert.False(decision.Allowed); Assert.False(view.IsReleased); Assert.False(fixture.Data.Leases[0].Disposed);
        Assert.False(fixture.Prompt.Reviews[0].CanSave); Assert.True(fixture.Prompt.Reviews[0].State!.Graph.IsDirty);
    }

    [Fact]
    public async Task DefaultDisposalDoesNotSilentlyDiscardLastDirtyView()
    {
        await using var fixture = new HostFixture(); var view = await fixture.Open(); await Dirty(view.Owner);
        await Assert.ThrowsAsync<DocumentContentException>(() => view.DisposeAsync().AsTask());
        Assert.Equal(0, fixture.Prompt.Calls); Assert.False(view.IsReleased); Assert.False(fixture.Data.Leases[0].Disposed);
        fixture.Prompt.Choice = EditingDraftChoice.Discard;
        Assert.True((await view.PrepareLeaveAsync(EditingLeaveReason.WindowClose, default)).Allowed);
        Assert.True(view.IsReleased); Assert.Equal(1, fixture.Data.Leases[0].Disposals);
    }

    [Fact]
    public async Task ActionAcceptedDuringDiscardReviewCannotBeDiscardedByStaleConfirmation()
    {
        await using var fixture = new HostFixture(); var view = await fixture.Open(); await Dirty(view.Owner);
        fixture.Prompt.Choice = EditingDraftChoice.Discard;
        fixture.Prompt.BeforeReturn = () => Dirty(view.Owner);
        var result = await view.PrepareLeaveAsync(EditingLeaveReason.Navigation, default);
        Assert.False(result.Allowed); Assert.False(view.IsReleased); Assert.False(fixture.Data.Leases[0].Disposed);
        Assert.Equal(2, (await view.Owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph.Revision);
        fixture.Prompt.BeforeReturn = null;
    }

    [Fact]
    public async Task DirtySigningIsRefusedWithoutDiscardPromptAndCleanSigningKeepsOwner()
    {
        await using var fixture = new HostFixture(); var view = await fixture.Open();
        Assert.True((await view.PrepareSignatureAsync(default)).Allowed); await Dirty(view.Owner);
        Assert.False((await view.PrepareSignatureAsync(default)).Allowed);
        Assert.Equal(0, fixture.Prompt.Calls); Assert.False(view.IsReleased); Assert.False(fixture.Data.Leases[0].Disposed);
    }

    [Fact]
    public async Task ShutdownCancelAfterFirstDiscardReviewLeavesEveryDraftIntact()
    {
        await using var fixture = new HostFixture();
        fixture.Data.Content.Set(new(1, 10, false, [fixture.Data.Image, fixture.Data.Image with { ImageId = 11 }]));
        var first = await fixture.Open(); var second = await fixture.Open(11); await Dirty(first.Owner); await Dirty(second.Owner);
        fixture.Prompt.Choices.Enqueue(EditingDraftChoice.Discard); fixture.Prompt.Choices.Enqueue(EditingDraftChoice.Cancel);
        Assert.False((await fixture.Host.PrepareShutdownAsync(default)).Allowed);
        Assert.False(first.IsReleased); Assert.False(second.IsReleased); Assert.All(fixture.Data.Leases, lease => Assert.False(lease.Disposed));
    }

    private static DocumentEditingOwnerRegistry Registry(EditingFixture fixture) => new(fixture.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
    private static async Task Dirty(DocumentEditingOwner owner)
    {
        var state = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.Equal(EditingRequestOutcome.Applied, (await owner.ExecuteAsync(new RotateEditingPages([state.Pages[0].Id], 1), default)).Outcome);
    }
    private sealed class Prompt : IEditingDraftInteraction
    {
        internal EditingDraftChoice Choice = EditingDraftChoice.Cancel;
        internal readonly Queue<EditingDraftChoice> Choices = [];
        internal readonly List<EditingDraftReview> Reviews = [];
        internal Func<Task>? BeforeReturn;
        internal int Calls;
        public async Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token)
        {
            Calls++; Reviews.Add(review); token.ThrowIfCancellationRequested(); if (BeforeReturn is not null) await BeforeReturn();
            return Choices.Count == 0 ? Choice : Choices.Dequeue();
        }
    }
    private sealed class HostFixture : IAsyncDisposable
    {
        internal readonly EditingFixture Data = new();
        internal readonly Prompt Prompt = new();
        internal readonly DocumentEditingOwnerRegistry Registry;
        internal readonly DocumentEditingHostService Host;
        internal HostFixture()
        { Registry = DocumentEditingHostTests.Registry(Data); Host = new(Registry, Prompt, NullLogger<DocumentEditingHostService>.Instance); }
        internal Task<DocumentEditingViewLease> Open(int image = 10) => Host.AcquireAsync(new(Data.Origin, Data.Image with { ImageId = image }), default);
        public async ValueTask DisposeAsync()
        {
            Prompt.BeforeReturn = null; Prompt.Choices.Clear(); Prompt.Choice = EditingDraftChoice.Discard;
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Host.PrepareShutdownAsync(deadline.Token); await Host.DisposeAsync(); await Registry.DisposeAsync();
        }
    }
}
