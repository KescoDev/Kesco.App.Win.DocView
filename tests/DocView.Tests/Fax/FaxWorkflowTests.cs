using DocView.Application;
using DocView.Domain;
using DocView.Simulation;

namespace DocView.Tests.Fax;

public sealed class FaxWorkflowTests
{
    [Fact]
    public async Task CapturedIncomingMutationIsNotRepeatedByDuplicateIntentOrUdp12()
    {
        var row = Row(); var endpoint = new SimulatedDeliveryEndpoint(); var source = new SimulatedFaxWorkspace(7, [row], endpoint);
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var service = new FaxWorkspaceService(source, source, owner);
        var mutation = new FaxMutation(Guid.NewGuid(), 7, row.Id, row.Version, FaxMutationKind.Spam, Value: true);
        Assert.Equal(DeliveryState.Accepted, (await service.MutateAsync(mutation, default)).State);
        Assert.Equal(DeliveryState.Accepted, (await service.MutateAsync(mutation, default)).State); Assert.Equal(1, source.Mutations);
        using var notifications = new FaxNotificationSession(); int refresh = 0; notifications.Invalidated += () => refresh++;
        var id = Guid.NewGuid(); notifications.Notify(12, id); notifications.Notify(12, id); notifications.Notify(13, Guid.NewGuid()); notifications.Notify(12, Guid.Empty);
        Assert.Equal(1, refresh); Assert.Equal(1, source.Mutations);
    }
    [Fact]
    public async Task OutgoingPropertiesAndMixedRightsAreRefusedWithoutAnyWrite()
    {
        var first = Row() with { Direction = FaxDirection.Outgoing }; var denied = Row(2) with { Rights = new(true, false, false, false, false) };
        var source = new SimulatedFaxWorkspace(7, [first, denied], new()); await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var service = new FaxWorkspaceService(source, source, owner);
        foreach (var row in new[] { first, denied })
            Assert.Equal(DeliveryIssue.Denied, (await service.MutateAsync(new(Guid.NewGuid(), 7, row.Id, row.Version, FaxMutationKind.Description, "Synthetic"), default)).Issue);
        Assert.Equal(0, source.Mutations);
    }
    [Fact]
    public async Task LateFileAndUnsavedFilterRemainIndependentFromListStatus()
    {
        var row = Row(); var source = new SimulatedFaxWorkspace(7, [row, Row(2) with { Saved = true }], new());
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var service = new FaxWorkspaceService(source, source, owner);
        Assert.Single((await service.ListAsync(new(7, 1, FaxDirection.Incoming, true), default)).Items);
        Assert.Equal(2, (await service.ListAsync(new(7, 1, FaxDirection.Incoming, false), default)).Items.Length);
        Assert.Null(await service.OpenAsync(7, row.Id, row.Version, default)); source.FileAvailable = true;
        await using var held = await service.OpenAsync(7, row.Id, row.Version, default); Assert.NotNull(held);
        Assert.Equal(0, source.Mutations);
    }
    [Fact]
    public async Task FaxResponseLostIsUnknownAndStatusLookupDoesNotDialAgain()
    {
        var row = Row() with { Direction = FaxDirection.Outgoing, Status = -1 }; Assert.True(row.CanMarkResend);
        Assert.False((row with { Status = 0 }).CanMarkResend);
        var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var source = new SimulatedFaxWorkspace(7, [row], endpoint) { FileAvailable = true };
        await using var owner = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore()); var flow = new FaxSendWorkflow(owner, source, source);
        var request = new FaxSendRequest(Guid.NewGuid(), 7, row.Id, row.Version, "Synthetic recipient", "SIMULATOR", "Synthetic subject");
        Assert.Equal(DeliveryState.Unknown, (await flow.SubmitAsync(request, default)).State);
        Assert.Equal(DeliveryState.Unknown, (await flow.SubmitAsync(request, default)).State);
        Assert.Equal(DeliveryState.Accepted, (await flow.ReconcileAsync(request.IntentId, 7, default)).State);
        Assert.Equal(1, endpoint.Effects); Assert.Equal(0, source.Held); Assert.Equal(0, source.Mutations);
        Assert.False(await source.CancelAsync("SIM", default));
    }
    internal static FaxSummary Row(int id = 1) => new(id, 1, FaxDirection.Incoming, 0, false, false, false,
        DateTimeOffset.UnixEpoch, "Synthetic fax", "synthetic.tif", "Synthetic sender", "Synthetic recipient", Guid.NewGuid(), new(true, true, true, true, true));
}
