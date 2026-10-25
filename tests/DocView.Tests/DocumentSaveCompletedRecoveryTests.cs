using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveCompletedRecoveryTests
{
    [Theory]
    [InlineData(DocumentSaveMode.NewDocument)]
    [InlineData(DocumentSaveMode.CopyImage)]
    public async Task CompletedCleanupCanResumeAfterStageEvidenceWasRemovedWithoutReprobingOrReplaying(DocumentSaveMode mode)
    {
        var ports = new Ports(mode) { FailPreparationCleanupOnce = true };
        await using (var first = ports.Coordinator())
        {
            var retained = await first.RecoverAsync(ports.Entry.OperationId, default);
            Assert.True(retained.IsComplete); Assert.True(retained.CanCheckpointNativeSource);
            Assert.True(retained.CleanupRequired); Assert.True(ports.Entry.CleanupPending);
            Assert.False(ports.StageEvidenceExists);
            Assert.Equal(ports.Entry.Identities, retained.Identities);
        }
        await using (var restarted = ports.Coordinator())
        {
            var recovered = await restarted.RecoverAsync(ports.Entry.OperationId, default);
            Assert.True(recovered.IsComplete); Assert.False(recovered.CleanupRequired);
            Assert.Equal(DocumentSaveIssue.None, recovered.Issue);
            Assert.False(ports.Entry.CleanupPending);
            Assert.Equal(2, ports.StageReleases); Assert.Equal(2, ports.PreparationReleases);
            Assert.Equal(1, ports.JournalWrites); Assert.Equal(0, ports.Probes);
            var original = ports.Entry;
            var historical = await restarted.RecoverAsync(original.OperationId, default);
            Assert.True(historical.IsComplete); Assert.Equal(original.Identities, historical.Identities);
            Assert.Equal(original, ports.Entry); Assert.Equal(2, ports.StageReleases); Assert.Equal(2, ports.PreparationReleases);
            Assert.Equal(0, ports.Probes); Assert.Equal(1, ports.JournalWrites);
        }
    }

    [Theory]
    [InlineData(DocumentSavePhase.ServerReturned)]
    [InlineData(DocumentSavePhase.ContentConfirmed)]
    [InlineData(DocumentSavePhase.Finalized)]
    public async Task NonterminalRecoveryStillRequiresPhysicalProbeAndRetainsEvidenceOnFailure(DocumentSavePhase phase)
    {
        var ports = new Ports(DocumentSaveMode.NewDocument);
        ports.Entry = ports.Entry with { Phase = phase, Completed = phase == DocumentSavePhase.Finalized ? ports.Entry.Required : DocumentSaveRequiredSteps.None };
        await using var coordinator = ports.Coordinator();
        var result = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome); Assert.False(result.IsComplete);
        Assert.Equal(DocumentSaveIssue.DependencyFailed, result.Issue);
        Assert.Equal(1, ports.Probes); Assert.Equal(0, ports.StageReleases); Assert.Equal(0, ports.PreparationReleases);
        Assert.Equal(0, ports.JournalWrites); Assert.True(ports.Entry.CleanupPending);
    }

    private sealed class Ports : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        internal DocumentSaveJournalEntry Entry;
        internal int Probes, StageReleases, PreparationReleases, JournalWrites;
        internal bool FailPreparationCleanupOnce, StageEvidenceExists = true;
        internal Ports(DocumentSaveMode mode)
        {
            var artifact = new DocumentSaveArtifact(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 128, new string('A', 64));
            Entry = new(Guid.NewGuid(), 7, 1, mode, 1, mode == DocumentSaveMode.NewDocument ? null : 41, null,
                DocumentSavePhase.Completed, artifact, Guid.NewGuid(), new(41, 51), DocumentSaveRequiredSteps.PropertiesAndPersons,
                DocumentSaveRequiredSteps.PropertiesAndPersons)
            { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, mode == DocumentSaveMode.NewDocument), CleanupPending = true };
            DocumentSaveJournalRules.Validate(Entry);
        }
        internal DocumentSaveCoordinator Coordinator() => new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult<DocumentSaveJournalEntry?>(operationId == Entry.OperationId ? Entry : null);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult(Entry.CleanupPending ? ImmutableArray.Create(Entry) : []);
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token)
        {
            Assert.Equal(Entry.Revision, expectedRevision); DocumentSaveJournalRules.ValidateTransition(Entry, entry);
            JournalWrites++; Entry = entry; return Task.CompletedTask;
        }
        Task IDocumentSaveStaging.ReleaseAsync(Guid operationId, CancellationToken token)
        { StageReleases++; StageEvidenceExists = false; return Task.CompletedTask; }
        Task IDocumentSavePreparation.ReleaseAsync(Guid operationId, CancellationToken token)
        {
            PreparationReleases++;
            if (FailPreparationCleanupOnce) { FailPreparationCleanupOnce = false; throw new IOException("Owned lease cleanup is temporarily unavailable."); }
            return Task.CompletedTask;
        }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
        {
            Probes++;
            throw new IOException(StageEvidenceExists ? "No current physical receipt." : "Completed cleanup removed stage evidence.");
        }
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => throw new InvalidOperationException("Recovery must not admit another save.");
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => throw new InvalidOperationException("Recovery must not prepare another output.");
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) => throw new InvalidOperationException("Recovery must not stage another output.");
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) => throw new InvalidOperationException("Recovery must not dispatch again.");
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => throw new InvalidOperationException("Recovery must not repeat finalization.");
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new InvalidOperationException("Recovery must not repeat optional actions.");
    }
}
