using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Fact]
    public async Task AcquisitionRecoveryNeverSharesAnUnvalidatedInflightResult()
    {
        var ports = new Ports { HoldDispatch = true };
        await using var coordinator = ports.Coordinator();
        var request = Request();
        var capture = new AcquisitionRequest(request.OperationId, 1, AcquisitionMode.NewDocument, null,
            [new(Guid.NewGuid(), "fixture.pdf", 128, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "", "v1")]);
        request = request with { AcquisitionFingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(capture) };
        var saving = coordinator.SubmitAsync(request, default);
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        try
        {
            var recovery = coordinator.RecoverAcquisitionAsync(capture with { ActorId = 2 }, DocumentSaveBackend.NativeArchive, default);
            Assert.NotSame(saving, recovery);
            var refused = await recovery.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, refused.Outcome); Assert.Null(refused.Identities);
            Assert.Equal(DocumentSaveIssue.Busy, refused.Issue);
        }
        finally { ports.Release.TrySetResult(); }
        await saving;
        var mismatch = await coordinator.RecoverAcquisitionAsync(capture with { ActorId = 2 }, DocumentSaveBackend.NativeArchive, default);
        Assert.Equal(DocumentSaveIssue.Denied, mismatch.Issue); Assert.Null(mismatch.Identities);
        var original = await coordinator.RecoverAcquisitionAsync(capture, DocumentSaveBackend.NativeArchive, default);
        Assert.Equal(DocumentSaveIssue.ReconciliationRequired, original.Issue);
        Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task AbortedCleanupRemainsExplicitAndRecoveryRetriesBothOwnersWithoutDispatch()
    {
        var ports = new Ports { RejectSecondAdmission = true, FailRelease = true };
        await using var coordinator = ports.Coordinator(); var request = Request();
        var rejected = await coordinator.SubmitAsync(request, default);
        Assert.True(rejected.CleanupRequired); Assert.Equal(DocumentSaveOutcome.Rejected, rejected.Outcome);
        Assert.Equal(2, ports.Releases); Assert.Equal(0, ports.Dispatches);
        ports.FailRelease = false;
        var recovered = await coordinator.RecoverAsync(request.OperationId, default);
        Assert.False(recovered.CleanupRequired); Assert.Equal(DocumentSaveOutcome.NotStarted, recovered.Outcome);
        Assert.Equal(4, ports.Releases); Assert.Equal(0, ports.Dispatches);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LostOrCancelledDispatchRetainsBarrierAndNeverResendsOnRecoveryOrRestart(bool cancel)
    {
        var ports = new Ports { CancelDispatch = cancel };
        var request = Request();
        await using (var coordinator = ports.Coordinator())
        {
            var result = await coordinator.SubmitAsync(request, CancellationToken.None);
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome);
            Assert.Equal(DocumentSavePhase.DispatchIntent, result.Phase);
            Assert.False(result.IsComplete);
            Assert.False(result.CanCheckpointNativeSource);
            Assert.Equal(0, ports.Releases);
            await coordinator.SubmitAsync(request, CancellationToken.None);
            await coordinator.RecoverAsync(request.OperationId, CancellationToken.None);
            await Assert.ThrowsAsync<ArgumentException>(async () => await coordinator.SubmitAsync(request, CancellationToken.None));
        }
        await using (var restarted = ports.Coordinator())
        {
            var observed = await restarted.RecoverAsync(request.OperationId, CancellationToken.None);
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, observed.Outcome);
            await Assert.ThrowsAsync<ArgumentException>(async () => await restarted.SubmitAsync(request, CancellationToken.None));
        }
        Assert.Equal(1, ports.Dispatches);
        Assert.Equal(1, ports.Preparations);
        Assert.Equal(0, ports.Finalizations);
        Assert.Equal(0, ports.Releases);
    }

    [Fact]
    public async Task DuplicateSubmitJoinsOneDispatchAndCannotRetargetTheCapturedAction()
    {
        var ports = new Ports { HoldDispatch = true };
        await using var coordinator = ports.Coordinator();
        var request = Request();
        var first = coordinator.SubmitAsync(request, CancellationToken.None);
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var second = coordinator.SubmitAsync(request, CancellationToken.None);
        Assert.Same(first, second);
        await Assert.ThrowsAsync<ArgumentException>(async () => await coordinator.SubmitAsync(request with { ActorId = 2 }, CancellationToken.None));
        ports.Release.TrySetResult();
        await first.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task RejectionAfterPreparationAbortsBeforeDispatchAndReleasesOnlyOwnedArtifacts()
    {
        var ports = new Ports { RejectSecondAdmission = true };
        await using var coordinator = ports.Coordinator();
        var result = await coordinator.SubmitAsync(Request(), CancellationToken.None);
        Assert.Equal(DocumentSaveOutcome.Rejected, result.Outcome);
        Assert.Equal(DocumentSavePhase.Aborted, result.Phase);
        Assert.Equal(0, ports.Dispatches);
        Assert.Equal(1, ports.Preparations);
        Assert.Equal(2, ports.Releases);
    }

    private static DocumentSaveRequest Request() => new(Guid.NewGuid(), 1, null, null,
        new LocalDocumentSaveSource(new(Guid.NewGuid())),
        new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null,
            new(new(1, "", "", null, false, ""), false, true, [1])),
        new(EditingOutputFormat.Pdf, [], []), [], null, []);

    private sealed class Ports : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        public bool CancelDispatch, HoldDispatch, RejectSecondAdmission, FailRelease;
        public int Dispatches, Preparations, Releases, Finalizations, Admissions;
        public Action<string>? Observe;
        public Func<CancellationToken, Task>? BeforeJournalRead;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private DocumentSaveJournalEntry? entry;
        private readonly DocumentSaveArtifact artifact = new(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64));
        public DocumentSaveCoordinator Coordinator(ILogger<DocumentSaveCoordinator>? logger = null) =>
            new(this, this, this, this, this, this, this, logger ?? NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        { Admissions++; return Task.FromResult(new DocumentSaveAdmission(RejectSecondAdmission && Admissions > 1 ? DocumentSaveIssue.Denied : DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.NativeArchive)); }
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token)
        { Observe?.Invoke("Prepare"); Preparations++; return Task.FromResult(artifact); }
        public Task ReleaseAsync(Guid operationId, CancellationToken token) { Releases++; if (FailRelease) throw new IOException("Injected cleanup refusal."); return Task.CompletedTask; }
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact value, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, value));
        public async Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token)
        { if (BeforeJournalRead is not null) await BeforeJournalRead(token); return entry; }
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult(entry is null ? ImmutableArray<DocumentSaveJournalEntry>.Empty : [entry]);
        public Task WriteAsync(DocumentSaveJournalEntry value, long? expectedRevision, CancellationToken token)
        {
            Assert.Equal(expectedRevision, entry?.Revision);
            DocumentSaveJournalRules.ValidateTransition(entry, value);
            entry = value; return Task.CompletedTask;
        }
        public async Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        {
            Observe?.Invoke("Dispatch");
            Dispatches++; Entered.TrySetResult();
            Assert.Equal(DocumentSavePhase.DispatchIntent, entry!.Phase);
            if (HoldDispatch) await Release.Task;
            if (CancelDispatch) throw new OperationCanceledException();
            throw new IOException("Synthetic lost response");
        }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry value, CancellationToken token) => Task.FromResult<DocumentSaveProbe?>(null);
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
        { Finalizations++; throw new NotSupportedException(); }
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new NotSupportedException();
    }
}
