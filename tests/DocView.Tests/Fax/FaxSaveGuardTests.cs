using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.Fax;

public sealed class FaxSaveGuardTests
{
    [Fact]
    public async Task AlreadyAssociatedFaxCannotReachB13AndLostSaveIsNotDispatchedTwice()
    {
        var row = FaxWorkflowTests.Row(); var store = new SimulatedFaxWorkspace(7, [row], new());
        var ports = new SavePorts(); await using var save = ports.Coordinator(); var workflow = new FaxSaveWorkflow(store, save);
        var origin = new FaxAcquisitionContext(7, 1, true); var fax = new DocumentSaveFax(1, true);
        var source = new AcquiredFaxDocumentSaveSource(Guid.NewGuid(), new(Guid.NewGuid(), new(origin, 7, fax, 1,
            new DateTime(2026, 10, 7), null, "synthetic@example.invalid", 1, "Sender", 2, "Recipient")), ports.Artifact);
        var request = new DocumentSaveRequest(Guid.NewGuid(), 7, null, null, source,
            new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, new(new(1, "", "", null, false, ""), false, true, [1])),
            new(EditingOutputFormat.Tiff, [], []), [], fax, []);
        request.Validate();
        store.Replace(row with { Saved = true });
        var conflict = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.SaveAsync(request, default));
        Assert.Equal(DocumentSaveIssue.Conflict, conflict.Issue); Assert.Equal(0, ports.Dispatches);
        store.Replace(row);
        var unknown = await workflow.SaveAsync(request, default); Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, unknown.Outcome);
        Assert.False(unknown.CanCheckpointNativeSource);
        Assert.Equal(unknown, await workflow.SaveAsync(request, default)); Assert.Equal(1, ports.Dispatches);
        store.Replace(row with { Saved = true });
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => workflow.SaveAsync(request with { OperationId = Guid.NewGuid() }, default));
        Assert.Equal(1, ports.Dispatches);
    }

    // Real B13 coordinator, isolated fake dependency ports. No physical/archive acceptance is claimed.
    private sealed class SavePorts : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        internal int Dispatches;
        internal readonly DocumentSaveArtifact Artifact = new(Guid.NewGuid(), EditingOutputFormat.Tiff, 1, 128, new string('A', 64));
        private DocumentSaveJournalEntry? entry;
        internal DocumentSaveCoordinator Coordinator() => new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.SimulatorArchive));
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => Task.FromResult(Artifact);
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveStage> StageAsync(Guid id, int archive, DocumentSaveArtifact artifact, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archive, artifact));
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid id, CancellationToken token) => Task.FromResult(entry);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult(entry is null ? ImmutableArray<DocumentSaveJournalEntry>.Empty : [entry]);
        public Task WriteAsync(DocumentSaveJournalEntry value, long? revision, CancellationToken token)
        { Assert.Equal(entry?.Revision, revision); DocumentSaveJournalRules.ValidateTransition(entry, value); entry = value; return Task.CompletedTask; }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatches++; throw new IOException("Synthetic lost B13 response"); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry value, CancellationToken token) => Task.FromResult<DocumentSaveProbe?>(null);
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe proof, CancellationToken token) => throw new NotSupportedException();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult result, CancellationToken token) => throw new NotSupportedException();
    }
}
