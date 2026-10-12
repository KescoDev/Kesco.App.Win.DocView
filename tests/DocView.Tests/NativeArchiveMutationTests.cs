using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace DocView.Tests;

/// <summary>Original native boundaries and actual protected journal with controlled SQL results, not external transfer acceptance.</summary>
public sealed partial class NativeArchiveMutationTests
{
    [Fact]
    public async Task ReopenedAbortedMutationRetainsKnownPreDispatchRefusalWithoutWrite()
    {
        var ports = new Ports { Refusal = DocumentSaveIssue.Denied, FailingCheck = 2 };
        var request = ports.Request(NativeArchiveMutationKind.DocumentDelete);
        await using (var first = ports.Service())
            Assert.Equal(NativeArchiveMutationOutcome.Rejected, (await first.ExecuteAsync(request, default)).Outcome);
        Assert.Equal("Aborted", ports.Entry!.Phase);
        await using var reopened = ports.Service();
        var recovered = await reopened.RecoverAsync(request.OperationId, default);
        Assert.Equal(NativeArchiveMutationOutcome.Rejected, recovered!.Outcome);
        Assert.Equal(DocumentSaveIssue.Denied, recovered.Issue);
        Assert.Equal(NativeArchiveMutationOutcome.Rejected, (await reopened.ExecuteAsync(request, default)).Outcome);
        Assert.Equal(0, ports.Writes);
    }
    [Fact]
    public async Task WrongActorRecoveryAndDifferentRequestCannotReuseRetainedMutation()
    {
        var ports = new Ports { LoseResponse = true }; var request = ports.Request(NativeArchiveMutationKind.DocumentDelete);
        await using var first = ports.Service(); await first.ExecuteAsync(request, default);
        await using var wrong = new NativeArchiveMutationBoundary(ports, ports, 2, NullLogger<NativeArchiveMutationBoundary>.Instance);
        await Assert.ThrowsAsync<DocumentSaveOperationException>(() => wrong.ReadRetainedRequestAsync(request.OperationId, default));
        var mismatch = request with { Kind = NativeArchiveMutationKind.ElectronicFormDelete };
        Assert.Equal(DocumentSaveIssue.InvalidReceipt, (await first.ExecuteAsync(mismatch, default)).Issue); Assert.Equal(1, ports.Writes);
    }
    [Fact]
    public async Task UnknownAndHistoricalRecoveryLogsRetainExactTargetsWithoutExceptionPayload()
    {
        var ports = new Ports { LoseResponse = true }; var request = ports.Request(NativeArchiveMutationKind.Merge);
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        await using var service = new NativeArchiveMutationBoundary(ports, ports, 1, logging.CreateLogger<NativeArchiveMutationBoundary>());
        Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await service.ExecuteAsync(request, default)).Outcome);
        await service.RecoverAsync(request.OperationId, default); await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("\"Phase\":\"Unknown\"", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(request.OperationId.ToString(), fields.GetProperty("OperationId").GetString());
        Assert.Equal(request.First.Properties.DocumentId, fields.GetProperty("DocumentId").GetInt32());
        Assert.Equal(request.Second!.Properties.DocumentId, fields.GetProperty("SecondDocumentId").GetInt32());
        Assert.Equal(request.Merge!.SurvivingDocumentId, fields.GetProperty("SurvivorId").GetInt32());
        Assert.Equal(request.Merge.RemovedDocumentId, fields.GetProperty("RemovedId").GetInt32());
        Assert.Contains("IOException", line); Assert.Contains("DependencyFailed", line);
        Assert.DoesNotContain(logs.Lines, value => value.Contains("Controlled original boundary reply loss", StringComparison.Ordinal));
        Assert.Contains(logs.Lines, value => value.Contains("HistoricalRecovery:DispatchIntent", StringComparison.Ordinal));
        Assert.Equal(1, ports.Writes);
    }

    [Theory]
    [InlineData(NativeArchiveMutationKind.DocumentDelete)]
    [InlineData(NativeArchiveMutationKind.ElectronicFormDelete)]
    [InlineData(NativeArchiveMutationKind.Merge)]
    public async Task NormalResponseAndExactPostconditionsRetainHistoricalReceiptWithoutReplay(NativeArchiveMutationKind kind)
    {
        var ports = new Ports(); var request = ports.Request(kind);
        await using var service = ports.Service(); var result = await service.ExecuteAsync(request, default);
        Assert.Equal(NativeArchiveMutationOutcome.ServerConfirmed, result.Outcome); result.Receipt!.Validate(); Assert.Equal(1, ports.Writes);
        await using var reopened = ports.Service(); var historical = await reopened.RecoverAsync(request.OperationId, default);
        Assert.Equal(NativeArchiveMutationOutcome.ServerConfirmed, historical!.Outcome);
        Assert.Equal(NativeArchiveMutationOutcome.ServerConfirmed, (await reopened.ExecuteAsync(request, default)).Outcome); Assert.Equal(1, ports.Writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LostResponseOrStorageFailureKeepsIntentAndNeverRepeatsPartialMutation(bool loseResponse)
    {
        var ports = new Ports { LoseResponse = loseResponse, FailConfirmation = !loseResponse }; var request = ports.Request(NativeArchiveMutationKind.Merge);
        await using var first = ports.Service(); Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await first.ExecuteAsync(request, default)).Outcome);
        Assert.Equal("DispatchIntent", ports.Entry!.Phase); ports.FailConfirmation = false;
        await using var restarted = ports.Service(); Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await restarted.ExecuteAsync(request, default)).Outcome);
        Assert.Equal(1, ports.Writes); Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await restarted.RecoverAsync(request.OperationId, default))!.Outcome);
    }

    [Theory]
    [InlineData(DocumentSaveIssue.Denied)]
    [InlineData(DocumentSaveIssue.Conflict)]
    public async Task FreshPrewriteGuardRefusesWithoutMutationOrDispatchIntent(DocumentSaveIssue issue)
    {
        var ports = new Ports { Refusal = issue }; await using var service = ports.Service();
        var result = await service.ExecuteAsync(ports.Request(NativeArchiveMutationKind.DocumentDelete), default);
        Assert.Equal(NativeArchiveMutationOutcome.Rejected, result.Outcome); Assert.Equal(issue, result.Issue); Assert.Equal(0, ports.Writes); Assert.Null(ports.Entry);
    }

    [Fact]
    public async Task RestartRestoresOriginalUnknownTargetsIntoRecoveryOnlyView()
    {
        var ports = new Ports { LoseResponse = true }; var request = ports.Request(NativeArchiveMutationKind.Merge);
        await using (var first = ports.Service()) await first.ExecuteAsync(request, default);
        await using var restarted = ports.Service(); var capture = await restarted.ReadRetainedRequestAsync(request.OperationId, default);
        Assert.NotNull(capture); Assert.True(capture.First.HasSameRevision(request.First));
        await using var view = new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.Merge, capture.First, capture.Second, null, new Prompt(), NullLoggerFactory.Instance, restarted);
        view.RestoreNativeOperation(capture, (await restarted.RecoverAsync(request.OperationId, default))!);
        Assert.False(view.ConfirmCommand.CanExecute(null)); Assert.False(view.MergeChoice!.CanEdit); Assert.True(view.RecoverCommand.CanExecute(null));
        await view.RecoverCommand.ExecuteAsync(); Assert.Equal(1, ports.Writes); Assert.Equal(DocumentArchiveReviewOutcome.OutcomeUnknown, view.Outcome);
    }

    [Fact]
    public async Task KnownNewReadFailureBeforeFenceIsRejectedWithoutMutation()
    {
        var ports = new Ports { FailPreflight = true }; await using var service = ports.Service();
        var result = await service.ExecuteAsync(ports.Request(NativeArchiveMutationKind.DocumentDelete), default);
        Assert.Equal(NativeArchiveMutationOutcome.Rejected, result.Outcome); Assert.Equal(0, ports.Writes); Assert.Null(ports.Entry);
    }

    [Fact]
    public async Task ElectronicFormWithoutImagesRequiresDistinctWholeDocumentConfirmation()
    {
        var ports = new Ports(); ports.First = ports.First with { Images = [], MainImageId = null };
        ports.Second = ports.First;
        await using var service = ports.Service(); var interaction = new Prompt();
        await using var model = new DocumentArchiveReviewViewModel(DocumentArchiveReviewKind.ElectronicFormDelete, ports.First, null, null,
            interaction, NullLoggerFactory.Instance, service);
        await model.ConfirmCommand.ExecuteAsync();
        Assert.Equal(new[] { DocumentArchiveReviewKind.ElectronicFormDelete, DocumentArchiveReviewKind.DocumentDelete }, interaction.Kinds);
        Assert.True(ports.Last!.WholeDocumentConfirmed); Assert.Equal(DocumentArchiveReviewOutcome.ServerConfirmed, model.Outcome);
        Assert.False(model.ConfirmCommand.CanExecute(null)); await model.RecoverCommand.ExecuteAsync(); Assert.Equal(1, ports.Writes);
    }

    [Fact]
    public async Task ActualJournalWorkerRetainsMixedMutationIntentAfterShutdownAndReopen()
    {
        var worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"); Assert.True(File.Exists(worker), worker);
        var root = Path.Combine(Path.GetTempPath(), "docview-save-journal-" + Guid.NewGuid().ToString("N"));
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2)); var token = deadline.Token;
        try
        {
            var ports = new Ports { LoseResponse = true }; var request = ports.Request(NativeArchiveMutationKind.DocumentDelete);
            var journal = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, root);
            await using (var service = ports.Service(journal)) Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await service.ExecuteAsync(request, token)).Outcome);
            var reopened = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, root);
            Assert.Equal("DispatchIntent", (await reopened.ReadMutationAsync(request.OperationId, token))!.Phase);
            var save = new DocumentSaveJournalEntry(Guid.NewGuid(), 0, 1, DocumentSaveMode.NewDocument, 1, null, null,
                DocumentSavePhase.Accepted, null, null, null, DocumentSaveRequiredSteps.PropertiesAndPersons, 0)
                { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, true) };
            await reopened.WriteAsync(save, null, token);
            Assert.Equal(save.OperationId, Assert.Single(await reopened.ReadPendingAsync(1, token)).OperationId);
            await using var restarted = ports.Service(reopened); Assert.Equal(NativeArchiveMutationOutcome.Unknown, (await restarted.ExecuteAsync(request, token)).Outcome);
            Assert.Equal(1, ports.Writes);
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }

    private sealed class Prompt : IDocumentArchiveReviewInteraction
    {
        internal List<DocumentArchiveReviewKind> Kinds = [];
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentMergeWarning> warnings, CancellationToken token) => Task.FromResult(true);
        public Task<bool> ConfirmDeletionAsync(DocumentArchiveReviewKind kind, DocumentMergeFacts target, CancellationToken token)
        { Kinds.Add(kind); return Task.FromResult(true); }
    }
    private sealed class Ports : INativeArchiveMutationRepository, INativeArchiveMutationJournal
    {
        internal DocumentMergeFacts First = DocumentImageWorkflowTests.Facts() with { Origin = new WorkDocumentContext(new(1)),
            Properties = DocumentImageWorkflowTests.Facts().Properties with { HasElectronicData = true } };
        internal DocumentMergeFacts Second;
        internal NativeArchiveMutationEntry? Entry; internal NativeArchiveMutationRequest? Last;
        internal int Writes, Checks, FailingCheck; internal bool LoseResponse, FailConfirmation, FailPreflight; internal DocumentSaveIssue Refusal;
        internal Func<CancellationToken, Task>? AfterDispatchRead;
        internal Action? AfterWrite;
        internal Action<string, CancellationToken>? JournalWrite;
        internal Func<string, CancellationToken, Task>? JournalWait;
        internal Ports()
        { Second = First with { Properties = First.Properties with { DocumentId = 21 }, Images = [.. First.Images.Select(image => image with { DocumentId = 21, ImageId = image.ImageId + 10 })], MainImageId = 22 }; }
        internal NativeArchiveMutationRequest Request(NativeArchiveMutationKind kind) => new(Guid.NewGuid(), kind, First,
            kind == NativeArchiveMutationKind.Merge ? Second : null, kind == NativeArchiveMutationKind.Merge ? DocumentMergeRules.Review(First, Second) : null);
        internal NativeArchiveMutationBoundary Service(INativeArchiveMutationJournal? journal = null) => new(this, journal ?? this, 1, NullLogger<NativeArchiveMutationBoundary>.Instance);
        public async Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); DocumentMergeFacts? facts = documentId == First.Properties.DocumentId ? First : Second;
            if (Writes > 0 && Last is { } request)
            {
                if (AfterDispatchRead is not null) await AfterDispatchRead(token);
                if (request.Kind == NativeArchiveMutationKind.Merge)
                    facts = documentId == request.Merge!.RemovedDocumentId ? null : Second with { Images = [.. Second.Images, .. First.Images.Select(image => image with { DocumentId = Second.Properties.DocumentId })] };
                else if (request.DeletesWholeDocument) facts = null;
                else facts = First with { Properties = First.Properties with { HasElectronicData = false } };
            }
            return facts;
        }
        public Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); if (FailPreflight) throw new IOException("Controlled read failure before effects");
            return Task.FromResult(FailingCheck > 0 && ++Checks != FailingCheck ? DocumentSaveIssue.None : Refusal); }
        public Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Last = request; Writes++; if (LoseResponse) throw new IOException("Controlled original boundary reply loss"); AfterWrite?.Invoke(); return Task.CompletedTask; }
        public Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid operationId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult(Entry); }
        public async Task WriteMutationAsync(NativeArchiveMutationEntry next, long? expectedRevision, CancellationToken token)
        { token.ThrowIfCancellationRequested(); JournalWrite?.Invoke(next.Phase, token); if (JournalWait is not null) await JournalWait(next.Phase, token);
            Assert.Equal(Entry?.Revision, expectedRevision); next.Validate(); if (FailConfirmation && next.Phase == "Confirmed") throw new IOException(); Entry = next; }
    }
}
