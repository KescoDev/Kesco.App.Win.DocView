using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;

namespace DocView.Tests.Mail;

public sealed class DeliveryCoordinatorTests
{
    private const string Fingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [Fact]
    public async Task AcceptedButLostReplyDoesNotSendAgainAcrossCoordinatorRestart()
    {
        var store = new SimulatedDeliveryAttemptStore(); var endpoint = new SimulatedDeliveryEndpoint { Behavior = SimulatedDeliveryBehavior.AcceptThenLoseReply };
        var id = Guid.NewGuid(); var held = new Hold();
        await using (var first = new DeliveryCoordinator(store))
        {
            var result = await first.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(held), (_, token) => endpoint.SubmitAsync(id, token), default);
            Assert.Equal(DeliveryState.Unknown, result.State); Assert.Equal(1, held.Releases);
        }
        await using var restarted = new DeliveryCoordinator(store);
        int prepares = 0;
        var replay = await restarted.SendAsync(id, Fingerprint, _ => { prepares++; return ValueTask.FromResult<IPreparedDelivery>(new Hold()); }, (_, token) => endpoint.SubmitAsync(id, token), default);
        Assert.Equal(DeliveryState.Unknown, replay.State); Assert.Equal(0, prepares); Assert.Equal(1, endpoint.Effects);
        var reconciled = await restarted.ReconcileAsync(id, token => endpoint.ReconcileAsync(id, token), default);
        Assert.Equal(DeliveryState.Accepted, reconciled.State); Assert.Equal(1, endpoint.Effects);
    }

    [Fact]
    public async Task DuplicateAndChangedCaptureDoNotLeakAdmissionOrRepeatPreparation()
    {
        await using var coordinator = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        int sends = 0; Guid id = Guid.NewGuid();
        ValueTask<DeliveryReceipt> Send(IPreparedDelivery _, CancellationToken token) { sends++; return ValueTask.FromResult(new DeliveryReceipt(id, DeliveryState.Accepted, DeliveryIssue.None, "SIM")); }
        var first = await coordinator.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()), Send, default);
        var duplicate = await coordinator.SendAsync(id, Fingerprint, _ => throw new InvalidOperationException(), Send, default);
        var changed = await coordinator.SendAsync(id, new string('B', 64), _ => throw new InvalidOperationException(), Send, default);
        Assert.Equal(first, duplicate); Assert.Equal(DeliveryIssue.Invalid, changed.Issue); Assert.Equal(1, sends);
        var other = Guid.NewGuid();
        var later = await coordinator.SendAsync(other, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()),
            (_, _) => ValueTask.FromResult(new DeliveryReceipt(other, DeliveryState.Accepted, DeliveryIssue.None, "SIM-OTHER")), default);
        Assert.Equal(DeliveryState.Accepted, later.State);
    }

    [Fact]
    public async Task ConcurrentIntentIsBusyAndCancellationAfterDispatchIsUnknownWithIndependentCleanup()
    {
        await using var coordinator = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); var hold = new Hold();
        using var cancel = new CancellationTokenSource(); Guid id = Guid.NewGuid();
        var running = coordinator.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(hold), async (_, token) =>
        { entered.SetResult(); await Task.Delay(TimeSpan.FromSeconds(10), token); return new(id, DeliveryState.Accepted, DeliveryIssue.None, "SIM"); }, cancel.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(DeliveryIssue.Busy, (await coordinator.SendAsync(Guid.NewGuid(), Fingerprint, _ => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), default)).Issue);
        cancel.Cancel(); var result = await running.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(DeliveryState.Unknown, result.State); Assert.Equal(1, hold.Releases); Assert.False(hold.CleanupCancelled);
    }

    [Fact]
    public async Task PreparationTimeoutNeverSubmitsAndPartialHoldsRemainOwnedForRetry()
    {
        await using var coordinator = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore(), TimeSpan.FromMilliseconds(50));
        int sends = 0; Guid id = Guid.NewGuid();
        var timed = await coordinator.SendAsync(id, Fingerprint, async token =>
        { await Task.Delay(TimeSpan.FromSeconds(10), token); return new Hold(); }, (_, _) => { sends++; throw new InvalidOperationException(); }, default);
        Assert.Equal(DeliveryState.NotStarted, timed.State); Assert.Equal(DeliveryIssue.TimedOut, timed.Issue); Assert.Equal(0, sends);
        var held = new Hold { Refusal = DeliveryIssue.PreparationFailed, FailRelease = true };
        var partial = await coordinator.SendAsync(Guid.NewGuid(), Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(held), (_, _) => { sends++; throw new InvalidOperationException(); }, default);
        Assert.Equal(DeliveryState.NotStarted, partial.State); Assert.Equal(DeliveryIssue.CleanupFailed, partial.Issue); Assert.Equal(0, sends);
        Assert.False(await coordinator.RetryCleanupAsync()); held.FailRelease = false; Assert.True(await coordinator.RetryCleanupAsync());
    }

    [Fact]
    public async Task LateCancellationKeepsActualAcceptanceAndMalformedReceiptRemainsUnknown()
    {
        await using var coordinator = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        Guid id = Guid.NewGuid(); using var cancellation = new CancellationTokenSource();
        var accepted = await coordinator.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()), (_, _) =>
        { cancellation.Cancel(); return ValueTask.FromResult(new DeliveryReceipt(id, DeliveryState.Accepted, DeliveryIssue.None, "SIM")); }, cancellation.Token);
        Assert.Equal(DeliveryState.Accepted, accepted.State);
        var invalid = await coordinator.SendAsync(Guid.NewGuid(), Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()), (_, _) =>
            ValueTask.FromResult(new DeliveryReceipt(Guid.NewGuid(), DeliveryState.Accepted, DeliveryIssue.None, "WRONG")), default);
        Assert.Equal(DeliveryState.Unknown, invalid.State);
    }

    [Fact]
    public async Task RealLocalJournalPersistsDispatchBarrierAndRefusesChangedTransition()
    {
        var root = Path.Combine(Path.GetTempPath(), "docview-b15-journal-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            var store = new FileDeliveryAttemptStore(root); var id = Guid.NewGuid();
            var first = new DeliveryAttempt(id, Fingerprint, false, null);
            Assert.True(await store.CreateAsync(first, default)); Assert.False(await store.CreateAsync(first, default));
            var barrier = first with { Dispatched = true }; Assert.True(await store.ReplaceAsync(first, barrier, default));
            var restarted = new FileDeliveryAttemptStore(root); Assert.Equal(barrier, await restarted.ReadAsync(id, default));
            await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await restarted.ReplaceAsync(barrier, first, default));
            Assert.DoesNotContain("Sender", File.ReadAllText(Path.Combine(root, id.ToString("N") + ".json")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Hold : IPreparedDelivery
    {
        internal int Releases; internal bool CleanupCancelled, FailRelease;
        internal DeliveryIssue Refusal;
        public DeliveryIssue PreparationIssue => Refusal;
        public ValueTask ReleaseAsync(CancellationToken token)
        { Releases++; CleanupCancelled |= token.IsCancellationRequested; if (FailRelease) throw new IOException("Synthetic cleanup refusal."); return ValueTask.CompletedTask; }
    }
}
