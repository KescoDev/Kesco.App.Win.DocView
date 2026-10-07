using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Fax;

public sealed class FaxReviewRegressionTests
{
    [Theory]
    [InlineData("number")]
    [InlineData("preparation")]
    [InlineData("final-rights")]
    public async Task NotStartedCanBeCorrectedInSameViewWithoutAutomaticRedial(string refusal)
    {
        var row = FaxWorkflowTests.Row() with { Direction = FaxDirection.Outgoing, Status = -1 };
        var endpoint = new SimulatedDeliveryEndpoint(); var source = new SimulatedFaxWorkspace(7, [row], endpoint) { FileAvailable = refusal != "preparation" };
        var preparation = new Preparation(source) { DenyFinal = refusal == "final-rights" };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new FaxViewModel(new(source, source, delivery), new(7, 1, FaxDirection.Outgoing, true), new(delivery, preparation, source));
        await model.RefreshAsync(); model.Select(row); model.FaxNumber = refusal == "number" ? "" : "SIMULATOR";
        await model.SendAsync(); Assert.Equal(DeliveryState.NotStarted, model.SendReceipt!.State); var refused = model.SendReceipt.IntentId;
        Assert.True(model.CanSubmitSend); Assert.Equal(0, endpoint.Effects); Assert.Equal(0, source.Held);
        model.FaxNumber = "SIMULATOR"; source.FileAvailable = true; preparation.DenyFinal = false;
        await model.SendAsync(); Assert.Equal(DeliveryState.Accepted, model.SendReceipt.State); Assert.NotEqual(refused, model.SendReceipt.IntentId);
        Assert.Equal(1, endpoint.Effects); Assert.Equal(0, source.Held); Assert.False(model.CanSubmitSend);
        await model.SendAsync(); Assert.Equal(1, endpoint.Effects);
    }

    [Fact]
    public async Task UnknownSendRetainsOriginalIntentAcrossRefreshAndSelectionAndAcceptedNeverRedials()
    {
        var row = FaxWorkflowTests.Row() with { Direction = FaxDirection.Outgoing, Status = -1 }; var other = row with { Id = 2, Version = Guid.NewGuid() };
        var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var source = new SimulatedFaxWorkspace(7, [row, other], endpoint) { FileAvailable = true };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new FaxViewModel(new(source, source, delivery), new(7, 1, FaxDirection.Outgoing, true), new(delivery, source, source));
        model.Select(row); model.FaxNumber = "SIMULATOR"; await model.SendAsync(); var original = model.SendReceipt!.IntentId;
        Assert.Equal(DeliveryState.Unknown, model.SendReceipt.State); await model.RefreshAsync(); model.Select(other); model.FaxNumber = "OTHER-SIMULATOR";
        await model.SendAsync(); Assert.False(model.CanSubmitSend); Assert.True(model.CanReconcileSend); Assert.Equal(1, endpoint.Effects);
        await model.ReconcileSendAsync(); Assert.Equal(original, model.SendReceipt.IntentId); Assert.Equal(DeliveryState.Accepted, model.SendReceipt.State);
        await model.RefreshAsync(); model.Select(row); await model.SendAsync(); Assert.Equal(1, endpoint.Effects); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task NotStartedFailedCleanupDoesNotAdmitCorrectedFaxUntilOwnedResourcesAreDrained()
    {
        var row = FaxWorkflowTests.Row(); var source = new SimulatedFaxWorkspace(7, [row], new()) { FileAvailable = true };
        var preparation = new Preparation(source) { DenyFinal = true, FailRelease = true };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new FaxViewModel(new(source, source, delivery), new(7, 1, FaxDirection.Incoming, true), new(delivery, preparation, source));
        model.Select(row); model.FaxNumber = "SIMULATOR"; await model.SendAsync();
        Assert.Equal(DeliveryState.NotStarted, model.SendReceipt!.State); Assert.Equal(DeliveryIssue.CleanupFailed, model.SendReceipt.Issue);
        preparation.DenyFinal = false; await model.SendAsync(); Assert.False(model.CanSubmitSend); Assert.Equal(1, source.Held);
        preparation.FailRelease = false; Assert.True(await delivery.RetryCleanupAsync()); Assert.Equal(0, source.Held);
    }

    private sealed class Preparation(SimulatedFaxWorkspace source) : IFaxSendPreparation
    {
        internal bool DenyFinal, FailRelease;
        public async ValueTask<IPreparedFax> PrepareAsync(FaxSendRequest request, CancellationToken token) => new Hold(await source.PrepareAsync(request, token), this);
        public ValueTask<bool> AuthorizeAsync(FaxSendRequest request, CancellationToken token) => DenyFinal ? ValueTask.FromResult(false) : source.AuthorizeAsync(request, token);
        private sealed class Hold(IPreparedFax held, Preparation owner) : IPreparedFax
        {
            public FaxSendRequest Request => held.Request;
            public ValueTask ReleaseAsync(CancellationToken token) => owner.FailRelease ? ValueTask.FromException(new IOException("Synthetic release refusal.")) : held.ReleaseAsync(token);
        }
    }
}
