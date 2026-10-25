using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveCompletedRecoveryTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(81)]
    public void NativeReplacementReceiptRequiresTheExactObservedMainPointerIncludingAbsence(int? expectedMain)
    {
        var ports = new Ports(DocumentSaveMode.CopyImage);
        var entry = ports.Entry with { Mode = DocumentSaveMode.ReplaceImage, TargetImageId = 51,
            ExpectedImage = new(null, 0, false), ReplacementMain = new(expectedMain) };
        var time = DateTime.UnixEpoch;
        var image = new DocumentImageMetadata(51, 41, time, 1, time, 1, 0, time, 1, "PDF", 2, 128, null, "");
        var properties = new DocumentPropertySnapshot(41, 1, new(1, "fixture", "", null, false, ""), null, 1, 1,
            time, time, [], [], false, true, 0, DocumentPropertyFields.All);
        var exact = new DocumentSaveProbe(new(41, 51), 1, entry.Artifact!, true, entry.Required,
            DocumentSaveBackend.NativeArchive, image, expectedMain, properties);
        Assert.True(DocumentSaveJournalRules.ConfirmsContent(entry, exact));
        Assert.False(DocumentSaveJournalRules.ConfirmsContent(entry, exact with { MainImageId = expectedMain is null ? 81 : null }));
        // Historical journals without this additive observation retain their original receipt contract.
        Assert.True(DocumentSaveJournalRules.ConfirmsContent(entry with { ReplacementMain = null }, exact));
    }
    [Fact]
    public async Task ConfirmedPartialRecoveryInvalidatesBeforeMissingFinalizationAndExplicitRecoveryRetriesFailedObserver()
    {
        var ports = new Ports(DocumentSaveMode.NewDocument);
        ports.Entry = ports.Entry with { Phase = DocumentSavePhase.ServerReturned, Completed = DocumentSaveRequiredSteps.None };
        var time = DateTime.UnixEpoch;
        var image = new DocumentImageMetadata(51, 41, time, 1, time, 1, 0, time, 1, "PDF", 2, 128, null, "");
        var properties = new DocumentPropertySnapshot(41, 1, new(1, "fixture", "", null, false, ""), null, 1, 1,
            time, time, [], [], false, true, 0, DocumentPropertyFields.All);
        ports.ValidProbe = new(new(41, 51), 1, ports.Entry.Artifact!, true, DocumentSaveRequiredSteps.None,
            DocumentSaveBackend.NativeArchive, image, 51, properties);
        var observer = new Observer { Fail = true, Before = () => Assert.Equal(DocumentSavePhase.ContentConfirmed, ports.Entry.Phase) };
        var editor = new EditorCompletion();
        await using var coordinator = ports.Coordinator(observer, editor);
        var partial = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.False(partial.IsComplete); Assert.Equal(DocumentSaveIssue.FinalizationIncomplete, partial.Issue);
        Assert.Contains(DocumentSaveIssue.DependencyFailed, partial.FollowUpIssues);
        Assert.Equal(1, observer.Calls); Assert.Equal(new(41, 51), observer.Last!.Identities);
        Assert.Equal(0, ports.StageReleases); Assert.Equal(0, ports.PreparationReleases);
        observer.Fail = false;
        var retried = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.False(retried.IsComplete); Assert.Equal(DocumentSaveIssue.FinalizationIncomplete, retried.Issue);
        Assert.Empty(retried.FollowUpIssues); Assert.Equal(2, observer.Calls); Assert.Equal(2, ports.Probes);
        Assert.Equal(0, editor.Calls); // Partial content confirmation cannot checkpoint any editor.
    }

    [Fact]
    public async Task DurableCompletedEditorHookRunsBeforeOwnedCleanupAndFailureRetainsConfirmationWithExplicitRetry()
    {
        var ports = new Ports(DocumentSaveMode.CopyImage);
        ports.Entry = ports.Entry with { Mode = DocumentSaveMode.ReplaceImage, TargetImageId = 51, ReplacementMain = new(51) };
        var time = DateTime.UnixEpoch;
        var image = new DocumentImageMetadata(51, 41, time, 1, time, 1, 0, time, 1, "PDF", 2, 128, null, "");
        var properties = new DocumentPropertySnapshot(41, 1, new(1, "fixture", "", null, false, ""), null, 1, 1,
            time, time, [], [], false, true, 0, DocumentPropertyFields.All);
        ports.ValidProbe = new(new(41, 51), 1, ports.Entry.Artifact!, true, ports.Entry.Required,
            DocumentSaveBackend.NativeArchive, image, 51, properties);
        var editor = new EditorCompletion { Fail = true };
        editor.Before = completed =>
        {
            Assert.Equal(DocumentSavePhase.Completed, completed.Phase);
            Assert.Equal(ports.Entry.Artifact, completed.Artifact);
            Assert.Equal(0, ports.PreparationReleases); Assert.Equal(0, ports.StageReleases);
            Assert.True(ports.StageEvidenceExists); Assert.True(ports.Entry.CleanupPending);
        };
        editor.VerifyPhysical = async (completed, token) =>
            Assert.True(DocumentSaveJournalRules.ConfirmsContent(completed, await ports.ProbeAsync(completed, token)));
        await using var coordinator = ports.Coordinator(editor: editor);
        var confirmed = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.True(confirmed.IsComplete); Assert.Contains(DocumentSaveIssue.DependencyFailed, confirmed.FollowUpIssues);
        Assert.True(confirmed.CleanupRequired); Assert.True(ports.Entry.CleanupPending);
        Assert.True(ports.StageEvidenceExists); Assert.Equal(0, ports.PreparationReleases); Assert.Equal(0, ports.StageReleases);
        editor.Fail = false;
        var retry = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.True(retry.IsComplete); Assert.Empty(retry.FollowUpIssues); Assert.Equal(2, editor.Calls);
        Assert.False(retry.CleanupRequired); Assert.False(ports.Entry.CleanupPending); Assert.False(ports.StageEvidenceExists);
        Assert.Equal(2, ports.Probes); Assert.Equal(1, ports.PreparationReleases); Assert.Equal(1, ports.StageReleases);
    }

    private sealed class EditorCompletion : IDocumentSaveEditorCompletion
    {
        internal int Calls;
        internal bool Fail;
        internal Action<DocumentSaveJournalEntry>? Before;
        internal Func<DocumentSaveJournalEntry, CancellationToken, Task>? VerifyPhysical;
        public async Task CompleteAsync(DocumentSaveJournalEntry completed, CancellationToken token)
        {
            Before?.Invoke(completed); Calls++;
            if (VerifyPhysical is not null) await VerifyPhysical(completed, token);
            if (Fail) throw new IOException("Isolated editor completion failure.");
        }
    }

    [Fact]
    public async Task CompletedReceiptObserverFailureDoesNotLoseConfirmationAndRetriesWithoutPhysicalStage()
    {
        var ports = new Ports(DocumentSaveMode.NewDocument) { StageEvidenceExists = false };
        var observer = new Observer { Fail = true };
        await using var coordinator = ports.Coordinator(observer);
        var confirmed = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.True(confirmed.IsComplete); Assert.Contains(DocumentSaveIssue.DependencyFailed, confirmed.FollowUpIssues);
        observer.Fail = false;
        var retried = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.True(retried.IsComplete); Assert.Empty(retried.FollowUpIssues);
        Assert.Equal(0, ports.Probes); Assert.Equal(2, observer.Calls);
    }

    [Fact]
    public async Task UncertainPhysicalProbeNeverPublishesContentInvalidation()
    {
        var ports = new Ports(DocumentSaveMode.NewDocument);
        ports.Entry = ports.Entry with { Phase = DocumentSavePhase.ServerReturned, Completed = DocumentSaveRequiredSteps.None };
        var observer = new Observer();
        await using var coordinator = ports.Coordinator(observer);
        var unknown = await coordinator.RecoverAsync(ports.Entry.OperationId, default);
        Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, unknown.Outcome); Assert.Equal(0, observer.Calls);
    }

    private sealed class Observer : IDocumentSaveContentObserver
    {
        internal bool Fail;
        internal int Calls;
        internal Action? Before;
        internal DocumentSaveContentChange? Last;
        public Task InvalidateAsync(DocumentSaveContentChange change, CancellationToken token)
        {
            Before?.Invoke(); Calls++; Last = change;
            if (Fail) throw new IOException("Isolated RAM notification failure.");
            return Task.CompletedTask;
        }
    }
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
        internal DocumentSaveProbe? ValidProbe;
        internal Ports(DocumentSaveMode mode)
        {
            var artifact = new DocumentSaveArtifact(Guid.NewGuid(), EditingOutputFormat.Pdf, 2, 128, new string('A', 64));
            Entry = new(Guid.NewGuid(), 7, 1, mode, 1, mode == DocumentSaveMode.NewDocument ? null : 41, null,
                DocumentSavePhase.Completed, artifact, Guid.NewGuid(), new(41, 51), DocumentSaveRequiredSteps.PropertiesAndPersons,
                DocumentSaveRequiredSteps.PropertiesAndPersons)
            { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, mode == DocumentSaveMode.NewDocument), CleanupPending = true };
            DocumentSaveJournalRules.Validate(Entry);
        }
        internal DocumentSaveCoordinator Coordinator(IDocumentSaveContentObserver? observer = null, IDocumentSaveEditorCompletion? editor = null) => new(this, this, this, this, this, this, this,
            NullLogger<DocumentSaveCoordinator>.Instance, contentObserver: observer, editorCompletion: editor);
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
            if (ValidProbe is not null && StageEvidenceExists) return Task.FromResult<DocumentSaveProbe?>(ValidProbe);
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
