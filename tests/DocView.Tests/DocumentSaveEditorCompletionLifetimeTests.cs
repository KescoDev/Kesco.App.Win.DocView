using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveEditorCompletionLifetimeTests
{
    [Fact]
    public async Task SubmittedNativeReplacementRetainsPhysicalEvidenceUntilTransientEditorCompletionRecovers()
    {
        var ports = new Ports();
        await using var coordinator = new DocumentSaveCoordinator(ports, ports, ports, ports, ports, ports, ports,
            NullLogger<DocumentSaveCoordinator>.Instance, editorCompletion: ports);
        var request = ports.Request();
        var initial = await coordinator.SubmitAsync(request, default);
        Assert.True(initial.IsComplete); Assert.True(initial.CleanupRequired);
        Assert.Contains(DocumentSaveIssue.DependencyFailed, initial.FollowUpIssues);
        Assert.Equal(DocumentSavePhase.Completed, ports.Entry!.Phase); Assert.True(ports.Entry.CleanupPending);
        Assert.True(ports.EvidenceExists); Assert.Equal(0, ports.StageReleases); Assert.Equal(0, ports.PreparationReleases);
        Assert.Equal(1, ports.EditorCalls);
        var writes = (ports.Admissions, ports.Preparations, ports.Stagings, ports.Dispatches, ports.Finalizations, ports.FollowUps);
        ports.FailEditor = false;
        var recovered = await coordinator.RecoverAsync(request.OperationId, default);
        Assert.True(recovered.IsComplete); Assert.False(recovered.CleanupRequired); Assert.Empty(recovered.FollowUpIssues);
        Assert.Equal(initial.Identities, recovered.Identities); Assert.False(ports.Entry.CleanupPending);
        Assert.False(ports.EvidenceExists); Assert.Equal(1, ports.StageReleases); Assert.Equal(1, ports.PreparationReleases);
        Assert.Equal(2, ports.EditorCalls); Assert.Equal(3, ports.PhysicalProbes);
        Assert.Equal(writes, (ports.Admissions, ports.Preparations, ports.Stagings, ports.Dispatches, ports.Finalizations, ports.FollowUps));
        // A consumed live ticket is an idempotent no-op, so released evidence is never needed again.
        await coordinator.RecoverAsync(request.OperationId, default);
        Assert.Equal(3, ports.PhysicalProbes); Assert.Equal(1, ports.StageReleases); Assert.Equal(1, ports.PreparationReleases);
    }

    private sealed class Ports : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps, IDocumentSaveEditorCompletion
    {
        internal DocumentSaveJournalEntry? Entry;
        internal bool EvidenceExists = true, FailEditor = true, EditorAdopted;
        internal int Admissions, Preparations, Stagings, Dispatches, Finalizations, FollowUps,
            EditorCalls, PhysicalProbes, StageReleases, PreparationReleases;
        private readonly DocumentSaveArtifact artifact = new(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 128, new('A', 64));
        private readonly DocumentImageMetadata image = new(51, 41, DateTime.UnixEpoch, 1, DateTime.UnixEpoch,
            1, 0, DateTime.UnixEpoch, 1, "PDF", 2, 128, null, "");
        private readonly DocumentPropertySnapshot properties = new(41, 1, new(1, "fixture", "", null, false, ""), null,
            1, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, [], [], false, true, 0, DocumentPropertyFields.All);

        internal DocumentSaveRequest Request()
        {
            var origin = new DocumentNodeContext(41);
            return new(Guid.NewGuid(), 1, origin, properties,
                new EditingDocumentSaveSource(Guid.NewGuid(), 1, new(origin, image, properties)),
                new(DocumentSaveMode.ReplaceImage, 1, 41, 51, null, false, null, new(properties.Values, true, false, [])),
                new(EditingOutputFormat.Pdf, [], []), [], null, []);
        }
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        {
            Admissions++;
            return Task.FromResult(new DocumentSaveAdmission(DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.NativeArchive)
                { LegacyNonAtomicReplacementAvailable = true, ReplacementMain = new(51) });
        }
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token)
        { Preparations++; return Task.FromResult(artifact); }
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact value, CancellationToken token)
        { Stagings++; return Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, value)); }
        Task IDocumentSavePreparation.ReleaseAsync(Guid operationId, CancellationToken token)
        { PreparationReleases++; return Task.CompletedTask; }
        Task IDocumentSaveStaging.ReleaseAsync(Guid operationId, CancellationToken token)
        { StageReleases++; EvidenceExists = false; return Task.CompletedTask; }
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token)
            => Task.FromResult(Entry?.OperationId == operationId ? Entry : null);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token)
            => Task.FromResult<ImmutableArray<DocumentSaveJournalEntry>>(Entry is { CleanupPending: true } entry ? [entry] : []);
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token)
        {
            Assert.Equal(Entry?.Revision, expectedRevision); DocumentSaveJournalRules.ValidateTransition(Entry, entry);
            Entry = entry; return Task.CompletedTask;
        }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatches++; return Task.FromResult(new DocumentSaveDispatchResult(new(41, 51), false)); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
        {
            PhysicalProbes++;
            if (!EvidenceExists) throw new IOException("Owned physical evidence was released.");
            return Task.FromResult<DocumentSaveProbe?>(new(new(41, 51), 1, artifact, true, entry.Completed,
                DocumentSaveBackend.NativeArchive, image, 51, properties));
        }
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe probe, CancellationToken token)
        { Finalizations++; return Task.FromResult(request.Required); }
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult result, CancellationToken token)
        { FollowUps++; return Task.FromResult<ImmutableArray<DocumentSaveIssue>>([]); }
        public async Task CompleteAsync(DocumentSaveJournalEntry completed, CancellationToken token)
        {
            EditorCalls++;
            if (EditorAdopted) return;
            var durable = await ReadAsync(completed.OperationId, token);
            Assert.Equal(DocumentSavePhase.Completed, durable!.Phase); Assert.True(durable.CleanupPending);
            Assert.True(DocumentSaveJournalRules.ConfirmsContent(durable, await ProbeAsync(durable, token)));
            if (FailEditor) throw new IOException("Transient editor completion failure after physical verification.");
            EditorAdopted = true;
        }
    }
}
