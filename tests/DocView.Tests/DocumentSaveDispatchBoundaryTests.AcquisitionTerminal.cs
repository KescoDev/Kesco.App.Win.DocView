using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Fact]
    public async Task OriginalAbortedB13AuthorityPreservesNoEffectAcrossRepeatedCleanupAndDeliveryRestart()
    {
        var ports = new Ports { RejectSecondAdmission = true, FailRelease = true };
        await using var saves = ports.Coordinator(); var request = Request();
        var capture = new AcquisitionRequest(request.OperationId, 1, AcquisitionMode.NewDocument, null,
            [new(Guid.NewGuid(), "synthetic.pdf", 128, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "", "v1")]);
        string fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(capture);
        var abort = await saves.SubmitAsync(request with { AcquisitionFingerprint = fingerprint }, default);
        Assert.Equal(DocumentSavePhase.Aborted, abort.Phase); Assert.True(abort.CleanupRequired);
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(Path.GetTempPath(), "docview-r08-unused-" + Guid.NewGuid().ToString("N")),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchive(), NullLogger<ProcessEditingArtifactProvider>.Instance);
        var consumer = new SingleFileAcquisitionSaveConsumer(provider, saves, 1, DocumentSaveBackend.NativeArchive, (_, _, _) => throw new InvalidOperationException());
        var store = new SimulatedDeliveryAttemptStore();
        await using (var first = new DeliveryCoordinator(store))
        {
            await first.SendAsync(capture.IntentId, fingerprint, _ => ValueTask.FromResult<IPreparedDelivery>(new EmptyHold()), (_, _) => throw new IOException(), default);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                var receipt = await first.ReconcileVerifiedAsync(capture.IntentId, fingerprint, token => consumer.ReconcileWithEvidenceAsync(capture, token), default, consumer.RecoveryAuthority);
                Assert.Equal(DeliveryState.NotStarted, receipt.State); Assert.Equal(DeliveryIssue.CleanupFailed, receipt.Issue);
            }
            Assert.True((await store.ReadAsync(capture.IntentId, default))!.VerifiedNotStarted);
            Assert.Equal(6, ports.Releases); Assert.Equal(0, ports.Dispatches);
        }
        await using var restarted = new DeliveryCoordinator(store);
        ports.FailRelease = false;
        var cleaned = await restarted.ReconcileVerifiedAsync(capture.IntentId, fingerprint, token => consumer.ReconcileWithEvidenceAsync(capture, token), default, consumer.RecoveryAuthority);
        // This fixture rejects the second admission. Recovery retains that denial;
        // clearing the cleanup obligation does not turn it into caller cancellation.
        Assert.Equal(DeliveryState.NotStarted, cleaned.State); Assert.Equal(DeliveryIssue.Denied, cleaned.Issue);
        Assert.Equal(8, ports.Releases); Assert.Equal(0, ports.Dispatches); Assert.Equal(1, ports.Preparations);
        Assert.Equal(cleaned, await restarted.SendAsync(capture.IntentId, fingerprint, _ => throw new InvalidOperationException(), (_, _) => throw new InvalidOperationException(), default));
    }
    private sealed class EmptyHold : IPreparedDelivery
    { public ValueTask ReleaseAsync(CancellationToken token) => ValueTask.CompletedTask; }
    private sealed class NoArchive : IArchiveLocationProvider
    { public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) => throw new InvalidOperationException(); }
}
