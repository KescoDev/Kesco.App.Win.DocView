using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;

namespace DocView.Tests.Mail;

public sealed class DeliveryTerminalRecoveryTests
{
    private const string Fingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CasFailureRemainsUnknownAndVerifiedAbortSurvivesActualJournalReopenWithoutReplay(bool throws)
    {
        string root = Path.Combine(Path.GetTempPath(), "docview-r08-terminal-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            Guid id = Guid.NewGuid(); var store = new RejectStore(new FileDeliveryAttemptStore(root)); int submits = 0;
            await using (var owner = new DeliveryCoordinator(store))
            {
                await owner.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()), (_, _) => { submits++; throw new IOException(); }, default);
                store.Reject = true; store.Throw = throws;
                Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(id, Fingerprint, _ => Proof(id), default, "B13")).State);
                Assert.False((await store.ReadAsync(id, default))!.VerifiedNotStarted);
                store.Reject = false;
                Assert.Equal(DeliveryState.NotStarted, (await owner.ReconcileVerifiedAsync(id, Fingerprint, _ => Proof(id), default, "B13")).State);
            }
            var disk = new FileDeliveryAttemptStore(root); Assert.True((await disk.ReadAsync(id, default))!.VerifiedNotStarted);
            await using var restarted = new DeliveryCoordinator(disk);
            var terminal = await restarted.ReconcileVerifiedAsync(id, Fingerprint, _ => throw new InvalidOperationException("Clean terminal must not query."), default, "B13");
            Assert.Equal(DeliveryState.Unknown, (await restarted.ReconcileVerifiedAsync(id, Fingerprint, _ => throw new InvalidOperationException(), default, "OTHER")).State);
            Assert.Equal(DeliveryState.NotStarted, terminal.State);
            Assert.Equal(terminal, await restarted.SendAsync(id, Fingerprint, _ => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), default));
            Assert.Equal(1, submits);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
    [Fact]
    public async Task GenericRefusalMissingWrongCaptureAndUncorrelatedProofCannotEstablishNoEffects()
    {
        string root = Path.Combine(Path.GetTempPath(), "docview-r08-conservative-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            Guid id = Guid.NewGuid(); await using var owner = new DeliveryCoordinator(new FileDeliveryAttemptStore(root));
            await owner.SendAsync(id, Fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new Hold()), (_, _) => throw new IOException(), default);
            var refusal = new DeliveryReceipt(id, DeliveryState.NotStarted, DeliveryIssue.Cancelled);
            Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileAsync(id, _ => ValueTask.FromResult(refusal), default)).State);
            Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(id, Fingerprint, _ => ValueTask.FromResult(new DeliveryReconciliation(refusal)), default)).State);
            foreach (var proof in new[] { new DeliveryTerminalEvidence(Guid.NewGuid(), Fingerprint, "B13"), new(id, new string('B', 64), "B13"), new(id, Fingerprint, "OTHER") })
                Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(id, Fingerprint, _ => ValueTask.FromResult(new DeliveryReconciliation(refusal, proof)), default, "B13")).State);
            Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(Guid.NewGuid(), Fingerprint, _ => throw new InvalidOperationException(), default)).State);
            Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(id, new string('B', 64), _ => throw new InvalidOperationException(), default)).State);
            Assert.Equal(DeliveryState.Unknown, (await owner.ReconcileVerifiedAsync(id, Fingerprint, _ => ValueTask.FromResult(new DeliveryReconciliation(new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed), new(id, Fingerprint, "B13"))), default, "B13")).State);
        }
        finally { Directory.Delete(root, recursive: true); }
    }
    private static ValueTask<DeliveryReconciliation> Proof(Guid id) => ValueTask.FromResult(new DeliveryReconciliation(new(id, DeliveryState.NotStarted, DeliveryIssue.Cancelled), new(id, Fingerprint, "B13")));
    private sealed class Hold : IPreparedDelivery
    { public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask; }
    private sealed class RejectStore(IDeliveryAttemptStore inner) : IDeliveryAttemptStore
    {
        internal bool Reject, Throw;
        public ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token) => inner.ReadAsync(id, token);
        public ValueTask<bool> CreateAsync(DeliveryAttempt value, CancellationToken token) => inner.CreateAsync(value, token);
        public ValueTask<bool> ReplaceAsync(DeliveryAttempt before, DeliveryAttempt after, CancellationToken token)
        { if (Reject) { if (Throw) throw new IOException(); return ValueTask.FromResult(false); } return inner.ReplaceAsync(before, after, token); }
    }
}
