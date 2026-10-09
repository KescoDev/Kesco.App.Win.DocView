using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Original native group orchestration, protected recovery metadata and durable no-replay barriers.</summary>
public sealed class NativeCompletionTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OwnedCoordinatorObservesNativeFenceUpdatesAndNeverRedispatchesContent(bool loseGroupReply)
    {
        var ports = new Ports { LoseResponse = loseGroupReply };
        var protector = new ProtectedNativeCompletionCapture(); ports.Entry = ports.Entry with { CompletionRecoveryEnvelope = protector.Protect(ports.Request) };
        var native = new NativeDocumentSaveCompletion(ports, ports, ports, protector, DocumentPropertyServiceTests.Service(ports.Properties),
            new(ports, NullLogger<DocumentCreationReviewService>.Instance), NullLogger<NativeDocumentSaveCompletion>.Instance);
        var forbidden = new ContentForbidden();
        await using var coordinator = new DocumentSaveCoordinator(forbidden, forbidden, forbidden, ports, ports, native, forbidden, NullLogger<DocumentSaveCoordinator>.Instance);
        var review = await coordinator.ReadCompletionAsync(ports.Entry.OperationId, default);
        var result = await coordinator.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default);
        Assert.Equal(1, ports.Groups); Assert.Equal(0, ports.Dispatches); Assert.NotNull(result.Identities);
        Assert.True(result.Phase is DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed);
        Assert.Equal(!loseGroupReply, ports.Entry.CompletionAttemptClosed); Assert.Equal(!loseGroupReply, result.IsComplete);
        if (loseGroupReply)
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => coordinator.ReadCompletionAsync(ports.Entry.OperationId, default));
        await coordinator.RecoverAsync(ports.Entry.OperationId, default); Assert.Equal(1, ports.Groups); Assert.Equal(0, ports.Dispatches);
    }

    private sealed class ContentForbidden : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveFollowUps
    {
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) => throw new InvalidOperationException("Continuation cannot enter content admission");
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) => throw new InvalidOperationException("Continuation cannot decode or prepare content");
        public Task<DocumentSaveStage> StageAsync(Guid operation, int archive, DocumentSaveArtifact artifact, CancellationToken token) => throw new InvalidOperationException("Continuation cannot stage content");
        public Task ReleaseAsync(Guid operation, CancellationToken token) => Task.CompletedTask;
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult result, CancellationToken token) => throw new InvalidOperationException("Recovery cannot replay optional actions");
    }

    [Fact]
    public async Task ExplicitContinuationUsesOriginalMissingGroupsWithoutAnotherContentDispatch()
    {
        var ports = new Ports(); var service = ports.Service(); var review = await service.ReadCompletionAsync(ports.Entry, default);
        Assert.Equal(0, ports.Groups); Assert.Equal(0, ports.Dispatches);
        var completed = await service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default);
        Assert.Equal(ports.Entry.Required, completed); Assert.True(ports.Entry.CompletionAttemptClosed); Assert.Equal(1, ports.Groups);
        Assert.Equal(0, ports.Dispatches); Assert.Equal(ports.Request.OperationId, ports.LastRequest!.OperationId);
        Assert.Equal(ports.Request.Source, ports.LastRequest.Source); Assert.Null(ports.LastRequest.PostSave);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ContinueCompletionAsync(new(Guid.NewGuid(), awaitReview(), []), default));
        DocumentSaveCompletionReview awaitReview() => review with { Content = ports.Probe(ports.Entry) };
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task FreshRevocationOrRevisionChangeRefusesBeforeAttemptFence(bool revoke)
    {
        var ports = new Ports(); var service = ports.Service(); var review = await service.ReadCompletionAsync(ports.Entry, default);
        if (revoke) ports.Properties.Denied = true;
        else ports.Properties.Current = ports.Properties.Current! with { Values = ports.Properties.Current!.Values with { Description = "changed" } };
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default));
        Assert.Equal(0, ports.Groups); Assert.Null(ports.Entry.CompletionAttemptId); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task LostGroupResponseKeepsDurableFenceAndRestartCannotRepeatIt()
    {
        var ports = new Ports { LoseResponse = true }; var service = ports.Service(); var review = await service.ReadCompletionAsync(ports.Entry, default);
        var error = await Assert.ThrowsAsync<DocumentSaveFinalizationException>(() => service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default));
        Assert.Equal(DocumentSaveIssue.ReconciliationRequired, error.Issue); Assert.False(ports.Entry.CompletionAttemptClosed); Assert.Equal(1, ports.Groups);
        var restarted = ports.Service(); var barrier = await Assert.ThrowsAsync<DocumentSaveOperationException>(() => restarted.ReadCompletionAsync(ports.Entry, default));
        Assert.Equal(DocumentSaveIssue.ReconciliationRequired, barrier.Issue); Assert.Equal(1, ports.Groups); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task KnownPrewriteRefusalClosesAttemptAndPermitsNewExplicitFreshReview()
    {
        var ports = new Ports { PrewriteDenied = true }; var service = ports.Service(); var review = await service.ReadCompletionAsync(ports.Entry, default);
        await Assert.ThrowsAsync<DocumentSaveFinalizationException>(() => service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default));
        Assert.True(ports.Entry.CompletionAttemptClosed); Assert.Equal(0, ports.Groups);
        ports.PrewriteDenied = false; review = await service.ReadCompletionAsync(ports.Entry, default);
        await service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), default); Assert.Equal(1, ports.Groups);
    }

    [Fact]
    public async Task CancelBeforeFenceCannotRunAnyOriginalGroup()
    {
        var ports = new Ports(); var service = ports.Service(); var review = await service.ReadCompletionAsync(ports.Entry, default);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), cancelled.Token));
        Assert.Null(ports.Entry.CompletionAttemptId); Assert.Equal(0, ports.Groups);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CurrentUserProtectedOriginalMetadataRoundTripsAndRejectsAnotherJournalActor(bool existing)
    {
        var ports = new Ports(); var request = ports.Request;
        if (existing) request = request with { DestinationOrigin = new WorkDocumentContext(new(1, null)), DestinationBaseline = ports.Properties.Current,
            Intent = request.Intent with { Mode = DocumentSaveMode.NewImage, DocumentId = 1 } };
        var protector = new ProtectedNativeCompletionCapture(); string envelope = protector.Protect(request);
        Assert.DoesNotContain("Description", envelope); Assert.True(envelope.Length <= 4096);
        var entry = ports.Entry with { Mode = request.Intent.Mode, TargetDocumentId = request.Intent.DocumentId, CompletionRecoveryEnvelope = envelope };
        var restored = protector.Recover(entry);
        Assert.Equal(request.Intent.Properties.Values, restored.Intent.Properties.Values); Assert.Equal(request.DestinationOrigin, restored.DestinationOrigin);
        Assert.Equal(request.Source, restored.Source); Assert.Equal(request.Intent.Properties.EditablePersonIds.ToArray(), restored.Intent.Properties.EditablePersonIds.ToArray());
        Assert.Equal(DocumentSaveIssue.Denied, Assert.Throws<DocumentSaveOperationException>(() => protector.Recover(entry with { ActorId = 2 })).Issue);
    }

    [Fact]
    public void ExistingJournalDoesNotPermitDroppingOpenFenceOrChangingProtectedCapture()
    {
        var ports = new Ports(); var before = ports.Entry with { CompletionAttemptId = Guid.NewGuid() };
        Assert.Throws<InvalidDataException>(() => DocumentSaveJournalRules.ValidateTransition(before, before with { Revision = before.Revision + 1, CompletionAttemptId = null }));
        Assert.Throws<InvalidDataException>(() => DocumentSaveJournalRules.ValidateTransition(before, before with { Revision = before.Revision + 1, CompletionRecoveryEnvelope = "AQ==", CompletionAttemptClosed = true }));
    }

    private sealed class Ports : IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, INativeDocumentSaveCompletionCapture, IDocumentCreationFactsReader
    {
        internal readonly DocumentPropertyServiceTests.Store Properties = new();
        internal DocumentSaveRequest Request; internal DocumentSaveJournalEntry Entry; internal DocumentSaveRequest? LastRequest;
        internal int Groups, Dispatches; internal bool LoseResponse, PrewriteDenied;
        internal Ports()
        {
            var values = Properties.Current!; var draft = new DocumentPropertyDraft(values.Values, true, false, [11, 12]);
            Request = new(Guid.NewGuid(), 1, null, null, new LocalDocumentSaveSource(new(Guid.NewGuid())),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, draft), new(EditingOutputFormat.Pdf, [], []), [], null, []);
            Entry = new(Request.OperationId, 3, 1, DocumentSaveMode.NewDocument, 1, null, null, DocumentSavePhase.ContentConfirmed,
                new(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64)), Guid.NewGuid(), new(1, 51), Request.Required, 0)
                { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, true), CompletionRecoveryEnvelope = "AA==" };
        }
        internal NativeDocumentSaveCompletion Service() => new(this, this, this, this, DocumentPropertyServiceTests.Service(Properties),
            new(this, NullLogger<DocumentCreationReviewService>.Instance), NullLogger<NativeDocumentSaveCompletion>.Instance);
        internal DocumentSaveProbe Probe(DocumentSaveJournalEntry entry)
        {
            var current = Properties.Current!; return new(entry.Identities!, 1, entry.Artifact!, true, entry.Completed, entry.Backend,
                new(51, 1, current.SavedAt, 1, current.ModifiedAt, 1, 0, current.ModifiedAt, 1, "PDF", 1, 128, null, ""), 51, current);
        }
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operation, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentSaveJournalEntry?>(Entry); }
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => Task.FromResult<ImmutableArray<DocumentSaveJournalEntry>>([Entry]);
        public Task WriteAsync(DocumentSaveJournalEntry next, long? expected, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Assert.Equal(Entry.Revision, expected); DocumentSaveJournalRules.ValidateTransition(Entry, next); Entry = next; return Task.CompletedTask; }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token) { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentSaveProbe?>(Probe(entry)); }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) { Dispatches++; throw new InvalidOperationException("Forbidden content replay"); }
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
        {
            Assert.NotNull(Entry.CompletionAttemptId); Assert.False(Entry.CompletionAttemptClosed); LastRequest = request;
            if (PrewriteDenied) throw new DocumentSaveFinalizationException(content.Completed, DocumentSaveIssue.Denied);
            Groups++; if (LoseResponse) throw new IOException("Controlled response loss"); return Task.FromResult(Entry.Required);
        }
        public string Protect(DocumentSaveRequest request) => "AA==";
        public DocumentSaveRequest Recover(DocumentSaveJournalEntry entry) => Request;
        Task<DocumentCreationFacts?> IDocumentCreationFactsReader.ReadAsync(int actor, DocumentPropertyDraft draft, CancellationToken token) => Task.FromResult<DocumentCreationFacts?>(new(10, true, true, false));
    }
}
