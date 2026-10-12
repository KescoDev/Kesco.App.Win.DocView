using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Native delete boundaries with real encrypted capture; SQL effects are controlled repository responses.</summary>
public sealed partial class NativeImageDeletionTests
{
    [Theory]
    [InlineData(DocumentSaveIssue.Conflict)]
    [InlineData(DocumentSaveIssue.Denied)]
    public async Task ReadOnlyRecoveryAndActualViewKeepAbortedRefusalWithoutReplay(DocumentSaveIssue issue)
    {
        var ports = new Ports { FailingCheck = 2, Refusal = issue }; var request = ports.Request();
        await ports.Boundary().DeleteImageOnceAsync(request, default);
        var checks = ports.Checks;
        await using var service = new DocumentImageDeletionService(ports.Boundary(), NullLogger<DocumentImageDeletionService>.Instance);
        var recovered = await service.RecoverAsync(request.Original.Origin, request.OperationId, request.Original.Properties.DocumentId, request.ImageId, default);
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, recovered.Outcome); Assert.Equal(issue, recovered.Issue);
        await using var view = new DocumentImageDeletionViewModel(service, request, new NoPrompt(), NullLogger<DocumentImageDeletionViewModel>.Instance, recovered);
        Assert.Contains("отклонено до выполнения", view.Status); Assert.False(view.CanDelete);
        Assert.True(view.RecoverCommand.CanExecute(null));
        await view.RecoverCommand.ExecuteAsync(null);
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, view.Result!.Outcome);
        ports.Entry = null;
        await view.RecoverCommand.ExecuteAsync(null);
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, view.Result!.Outcome);
        Assert.Contains("отклонено до выполнения", view.Status);
        Assert.Equal(checks, ports.Checks); Assert.Equal(0, ports.Writes);
    }
    [Fact]
    public async Task OutcomeRecoveryChecksEveryCapturedIdentityAndKeepsDispatchedUnknown()
    {
        var ports = new Ports { LoseResponse = true }; var request = ports.Request();
        await ports.Boundary().DeleteImageOnceAsync(request, default);
        await using var service = new DocumentImageDeletionService(ports.Boundary(), NullLogger<DocumentImageDeletionService>.Instance);
        var origin = request.Original.Origin; int documentId = request.Original.Properties.DocumentId;
        Assert.Equal(DocumentImageDeletionOutcome.OutcomeUnknown, (await service.RecoverAsync(origin, request.OperationId, documentId, request.ImageId, default)).Outcome);
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, (await service.RecoverAsync(origin, request.OperationId, documentId + 1, request.ImageId, default)).Issue);
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, (await service.RecoverAsync(origin, request.OperationId, documentId, request.ImageId + 1, default)).Issue);
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, (await service.RecoverAsync(origin, Guid.NewGuid(), documentId, request.ImageId, default)).Issue);
        await using var wrong = new DocumentImageDeletionService(new NativeImageDeletionBoundary(ports, ports, 2, NullLogger<NativeImageDeletionBoundary>.Instance), NullLogger<DocumentImageDeletionService>.Instance);
        Assert.Equal(DocumentSaveIssue.Denied, (await wrong.RecoverAsync(origin, request.OperationId, documentId, request.ImageId, default)).Issue);
        Assert.Equal(1, ports.Writes);
    }
    [Fact]
    public async Task ReopenedAbortedImageDeletionIsKnownRefusalAndDoesNotBecomeUnknown()
    {
        var ports = new Ports { FailingCheck = 2, Refusal = DocumentSaveIssue.Conflict }; var request = ports.Request();
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, (await ports.Boundary().DeleteImageOnceAsync(request, default)).Outcome);
        Assert.Equal("Aborted", ports.Entry!.Phase);
        var reopened = await ports.Boundary().DeleteImageOnceAsync(request, default);
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, reopened.Outcome);
        Assert.Equal(DocumentSaveIssue.Conflict, reopened.Issue); Assert.Equal(0, ports.Writes);
    }
    [Fact]
    public async Task WrongActorRecoveryAndDifferentImageCannotReuseRetainedDeletion()
    {
        var ports = new Ports { LoseResponse = true }; var request = ports.Request(); await ports.Boundary().DeleteImageOnceAsync(request, default);
        var wrong = new NativeImageDeletionBoundary(ports, ports, 2, NullLogger<NativeImageDeletionBoundary>.Instance);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => wrong.ReadRetainedRequestAsync(request.OperationId, default));
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, (await ports.Boundary().DeleteImageOnceAsync(request with { ImageId = 12 }, default)).Issue);
        Assert.Equal(1, ports.Writes);
    }
    [Fact]
    public async Task ConfirmedExactReceiptSurvivesRestartAndNeverCallsDeleteTwice()
    {
        var ports = new Ports(); var request = ports.Request(); var result = await ports.Boundary().DeleteImageOnceAsync(request, default);
        Assert.True(result.IsComplete); Assert.Equal(1, ports.Writes); Assert.Equal("Confirmed", ports.Entry!.Phase);
        Assert.DoesNotContain("Properties", ports.Entry.ProtectedState);
        var restarted = ports.Boundary(); var receipt = await restarted.RecoverImageDeletionAsync(request.Original.Origin, request.OperationId, default);
        var capture = await restarted.ReadRetainedRequestAsync(request.OperationId, default);
        Assert.NotNull(capture); Assert.Equal(request.ImageId, capture.ImageId); Assert.True(request.Original.HasSameRevision(capture.Original));
        Assert.NotNull(receipt); Assert.True(result.Receipt!.After.HasSameRevision(receipt.After));
        var duplicate = await restarted.DeleteImageOnceAsync(request, default);
        Assert.True(duplicate.IsComplete); Assert.Equal(1, ports.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostResponseOrInvalidPostconditionRetainsIntentAndCannotReplay(bool lostResponse)
    {
        var ports = new Ports { LoseResponse = lostResponse, InvalidAfter = !lostResponse }; var request = ports.Request();
        var result = await ports.Boundary().DeleteImageOnceAsync(request, default);
        Assert.Equal(DocumentImageDeletionOutcome.OutcomeUnknown, result.Outcome); Assert.Equal("DispatchIntent", ports.Entry!.Phase);
        Assert.Null(await ports.Boundary().RecoverImageDeletionAsync(request.Original.Origin, request.OperationId, default));
        var retained = await ports.Boundary().ReadRetainedRequestAsync(request.OperationId, default);
        Assert.NotNull(retained); Assert.True(request.Original.HasSameRevision(retained.Original));
        var duplicate = await ports.Boundary().DeleteImageOnceAsync(request, default);
        Assert.Equal(DocumentImageDeletionOutcome.OutcomeUnknown, duplicate.Outcome); Assert.Equal(1, ports.Writes);
    }

    [Theory]
    [InlineData(DocumentSaveIssue.Denied, 1)]
    [InlineData(DocumentSaveIssue.Conflict, 2)]
    public async Task AdmissionOrRevocationBeforeDispatchHasNoSqlEffect(DocumentSaveIssue issue, int failingCheck)
    {
        var ports = new Ports { FailingCheck = failingCheck, Refusal = issue };
        var result = await ports.Boundary().DeleteImageOnceAsync(ports.Request(), default);
        Assert.Equal(DocumentImageDeletionOutcome.Rejected, result.Outcome); Assert.Equal(issue, result.Issue); Assert.Equal(0, ports.Writes);
        Assert.Equal(failingCheck == 1 ? null : "Aborted", ports.Entry?.Phase);
    }

    [Fact]
    public async Task CancelBeforeAdmissionDoesNotCreateJournalOrWrite()
    {
        var ports = new Ports(); using var cancel = new CancellationTokenSource(); cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ports.Boundary().DeleteImageOnceAsync(ports.Request(), cancel.Token));
        Assert.Null(ports.Entry); Assert.Equal(0, ports.Writes);
    }

    [Fact]
    public async Task JournalFailureAfterActualDeleteIsUnknownAndRetainedIntentFencesRestart()
    {
        var ports = new Ports { FailConfirmation = true }; var request = ports.Request();
        Assert.False((await ports.Boundary().DeleteImageOnceAsync(request, default)).IsComplete);
        Assert.Equal("DispatchIntent", ports.Entry!.Phase);
        ports.FailConfirmation = false;
        Assert.False((await ports.Boundary().DeleteImageOnceAsync(request, default)).IsComplete); Assert.Equal(1, ports.Writes);
    }

    [Fact]
    public async Task ActualPrivateWorkerRetainsUnknownDeletionAlongsideSaveInventoryAcrossReopen()
    {
        var worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"); Assert.True(File.Exists(worker), worker);
        var root = Path.Combine(Path.GetTempPath(), "docview-save-journal-" + Guid.NewGuid().ToString("N"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var token = deadline.Token;
        try
        {
            var journal = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, root);
            var ports = new Ports { LoseResponse = true }; var request = ports.Request();
            var result = await ports.Boundary(journal).DeleteImageOnceAsync(request, token); Assert.False(result.IsComplete);
            var reopened = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, root);
            Assert.Equal("DispatchIntent", (await reopened.ReadImageDeletionAsync(request.OperationId, token))!.Phase);
            Assert.Empty(await reopened.ReadPendingAsync(256, token));
            Assert.False((await ports.Boundary(reopened).DeleteImageOnceAsync(request, token)).IsComplete); Assert.Equal(1, ports.Writes);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class NoPrompt : IDocumentImageDeletionInteraction
    {
        public Task<bool> ConfirmAsync(DocumentImageDeletionRequest request, CancellationToken token) => throw new InvalidOperationException("Recovery must not confirm a new deletion.");
    }
    private sealed class Ports : INativeImageDeletionRepository, INativeImageDeletionJournal
    {
        internal DocumentMergeFacts Before = DocumentImageWorkflowTests.Facts() with { Origin = new WorkDocumentContext(new(1, null)) };
        internal NativeImageDeletionEntry? Entry; internal int Writes, Checks, FailingCheck;
        internal bool LoseResponse, InvalidAfter, FailConfirmation;
        internal DocumentSaveIssue Refusal;
        internal Action<CancellationToken>? AfterDispatchRead;
        internal Action? AfterWrite;
        internal Action<string, CancellationToken>? JournalWrite;
        internal Func<string, CancellationToken, Task>? JournalWait;
        internal DocumentImageDeletionRequest Request() => new(Guid.NewGuid(), Before, 13);
        internal NativeImageDeletionBoundary Boundary(INativeImageDeletionJournal? journal = null) => new(this, journal ?? this, 1, NullLogger<NativeImageDeletionBoundary>.Instance);
        public Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); var after = Writes == 0 || InvalidAfter ? Before : DocumentImageWorkflowTests.CompletedDeletion(Guid.NewGuid(), Before).Receipt!.After;
            if (Writes > 0) AfterDispatchRead?.Invoke(token);
            return Task.FromResult<DocumentMergeFacts?>(after);
        }
        public Task<DocumentSaveIssue> CheckAsync(DocumentImageDeletionRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(++Checks == FailingCheck ? Refusal : DocumentSaveIssue.None); }
        public Task DeleteAsync(int imageId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Assert.Equal(13, imageId); Writes++; if (LoseResponse) throw new IOException("Controlled missing acknowledgement"); AfterWrite?.Invoke(); return Task.CompletedTask; }
        public Task<NativeImageDeletionEntry?> ReadImageDeletionAsync(Guid operationId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(Entry); }
        public async Task WriteImageDeletionAsync(NativeImageDeletionEntry next, long? expectedRevision, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Assert.Equal(Entry?.Revision, expectedRevision); next.Validate();
            JournalWrite?.Invoke(next.Phase, token);
            if (JournalWait is not null) await JournalWait(next.Phase, token);
            if (next.Phase == "Confirmed" && FailConfirmation) throw new IOException("Controlled journal failure");
            Entry = next;
        }
    }
}
