using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentSaveSubsetDesktopTests
{
    [Theory]
    [InlineData("Precheck", DocumentEditingAvailability.Available, 0)]
    [InlineData("PreAdmission", DocumentEditingAvailability.Available, 0)]
    [InlineData("Partial", DocumentEditingAvailability.Conflict, 1)]
    [InlineData("FinalizerThrows", DocumentEditingAvailability.Conflict, 1)]
    [InlineData("DispatchThrows", DocumentEditingAvailability.Conflict, 1)]
    [InlineData("DispatchCancels", DocumentEditingAvailability.Conflict, 1)]
    [InlineData("Complete", DocumentEditingAvailability.Conflict, 1)]
    public async Task RemainderSubmitUsesExactLiveCaptureAndFinishesFromActualPhysicalDisposition(string scenario,
        DocumentEditingAvailability expectedAvailability, int dispatches)
    {
        // Real editor queue, preparation/remainder owner and coordinator; deterministic synthetic server ports, no SQL.
        await using var fixture = await PreparedSubset.OpenAsync(dirtySource: true);
        var key = new DocumentEditingOwnerKey(fixture.Origin, fixture.Data.Image);
        var owner = (await fixture.Registry.GetOrOpenAsync(key, default)).Owner!;
        var original = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
        Assert.True(original.IsDirty);
        var ports = new RemainderSubmitPorts(fixture, scenario, async () =>
            Assert.Equal(EditingRequestOutcome.Busy, (await owner.ExecuteAsync(new RotateEditingPages([original.Pages[0].Id], 1), default)).Outcome));
        var first = fixture.Journal.Entry!;
        fixture.Journal.ReadOverride = operation => operation == first.OperationId ? first : ports.Entry;
        await using var coordinator = new DocumentSaveCoordinator(ports, ports, ports, ports, ports, ports, ports,
            NullLogger<DocumentSaveCoordinator>.Instance);
        var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Data.Properties), fixture.Data.Content,
            NullLogger<DocumentEditingAccessService>.Instance);
        var replacement = new DocumentSaveRemainderReplacement(fixture.Origin, fixture.Remainders, access, ports,
            coordinator, fixture.Registry, fixture.Data.Content);
        var review = await replacement.ReviewAsync(fixture.Operation, default);
        if (scenario == "Precheck")
        {
            Assert.Equal(DocumentSaveIssue.Denied, (await Assert.ThrowsAsync<DocumentSaveOperationException>(() => replacement.SubmitAsync(review, default))).Issue);
            Assert.False(replacement.HasSubmitted(fixture.Operation));
        }
        else
        {
            var result = await replacement.SubmitAsync(review, default);
            Assert.Equal(scenario == "Complete", result.IsComplete);
            if (scenario is "Partial" or "FinalizerThrows") Assert.Equal(DocumentSavePhase.ContentConfirmed, result.Phase);
            if (scenario == "PreAdmission") Assert.Equal(DocumentSaveOutcome.Rejected, result.Outcome);
            if (scenario is "DispatchThrows" or "DispatchCancels") Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome);
        }
        var observed = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!;
        Assert.Equal(original, observed.Graph); Assert.True(observed.Graph.IsDirty);
        Assert.Equal(expectedAvailability, observed.Availability); Assert.Equal(dispatches, ports.Dispatches);
        Assert.False(fixture.Data.Leases[0].Disposed); // Source is retained, never closed or checkpointed by a subset replacement.
        // Deterministic test-only terminal evidence permits teardown after the uncertainty assertions.
        await ports.FinishSyntheticTerminalAsync();
        await fixture.Preparation.ReleaseAsync(review.Request.OperationId, default);
        await fixture.Remainders.DiscardAsync(fixture.Operation, default); fixture.Released = true;
        await fixture.Registry.CloseAsync(key, original.Revision, true, default);
    }

    private sealed class RemainderSubmitPorts(PreparedSubset fixture, string scenario, Func<Task> assertFrozen) :
        IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveJournal,
        IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        internal DocumentSaveJournalEntry? Entry;
        internal int Dispatches;
        private int admissions;
        public async Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token)
        {
            admissions++;
            if (admissions == 2 || admissions == 3) await assertFrozen();
            return new(scenario == "Precheck" && admissions == 2 || scenario == "PreAdmission" && admissions == 3
                ? DocumentSaveIssue.Denied : DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.NativeArchive)
            { LegacyNonAtomicReplacementAvailable = true, ReplacementMain = new(fixture.Data.Image.ImageId) };
        }
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => fixture.Preparation.PrepareAsync(request, token);
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => fixture.Preparation.ReleaseAsync(operationId, token);
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) =>
            Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, artifact));
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(Entry);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult(Entry is null ? ImmutableArray<DocumentSaveJournalEntry>.Empty : [Entry]);
        public Task WriteAsync(DocumentSaveJournalEntry next, long? revision, CancellationToken token)
        {
            Assert.Equal(Entry?.Revision, revision); DocumentSaveJournalRules.ValidateTransition(Entry, next); Entry = next; return Task.CompletedTask;
        }
        public async Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        {
            Dispatches++; await assertFrozen();
            if (scenario == "DispatchThrows") throw new IOException("Synthetic interrupted dispatch.");
            if (scenario == "DispatchCancels") throw new OperationCanceledException();
            return new(new(fixture.Data.Image.DocumentId, fixture.Data.Image.ImageId), false);
        }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
        {
            var image = fixture.Data.Image with { Format = "PDF", Pages = entry.Artifact!.Pages, Bytes = entry.Artifact.Bytes, ModifiedBy = 1 };
            return Task.FromResult<DocumentSaveProbe?>(new(entry.Identities!, 1, entry.Artifact, true, entry.Completed,
                DocumentSaveBackend.NativeArchive, image, fixture.Data.Image.ImageId, fixture.Data.Properties.Current!));
        }
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe probe, CancellationToken token)
        {
            if (scenario == "FinalizerThrows") throw new IOException("Synthetic failure after confirmed file.");
            return Task.FromResult(scenario == "Partial" ? DocumentSaveRequiredSteps.None : request.Required);
        }
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => Task.FromResult(ImmutableArray<DocumentSaveIssue>.Empty);
        internal async Task FinishSyntheticTerminalAsync()
        {
            if (Entry is not { } current || current.Phase is DocumentSavePhase.Completed or DocumentSavePhase.Aborted) return;
            if (current.Phase == DocumentSavePhase.DispatchIntent)
            {
                await WriteAsync(current with { Revision = current.Revision + 1, Phase = DocumentSavePhase.Aborted, AbortIssue = DocumentSaveIssue.Cancelled }, current.Revision, default);
                return;
            }
            if (current.Phase != DocumentSavePhase.ContentConfirmed) throw new InvalidOperationException("Unexpected test-only terminal shape.");
            await WriteAsync(current with { Revision = current.Revision + 1, Phase = DocumentSavePhase.Finalized, Completed = current.Required }, current.Revision, default);
            current = Entry!;
            await WriteAsync(current with { Revision = current.Revision + 1, Phase = DocumentSavePhase.Completed }, current.Revision, default);
        }
    }
}
