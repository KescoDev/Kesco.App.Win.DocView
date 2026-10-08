using System.Security.Cryptography;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using System.Collections.Immutable;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

/// <summary>Real held native bytes, existing B13 durable store and private archive; no shared fixtures or SQL.</summary>
[Collection("Decoder processes")]
public sealed class DocumentSaveAcquisitionTests
{
    [Theory]
    [InlineData(false, false, 1, false)]
    [InlineData(true, false, 1, false)]
    [InlineData(false, true, 1, false)]
    [InlineData(false, false, 2, false)]
    [InlineData(true, false, 2, false)]
    [InlineData(false, false, 2, true)]
    public async Task OriginalHeldImportReopensBothOwnersAndRecoversWithoutSourceReplay(bool lostReply, bool cleanupBlocked, int files, bool malformedLast)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(3)); var token = limit.Token;
        string scope = Guid.NewGuid().ToString("N"), temporary = Path.GetTempPath();
        string incoming = Path.Combine(temporary, "docview-incoming-" + scope);
        string attempts = Path.Combine(temporary, "docview-delivery-" + scope);
        string archive = Path.Combine(temporary, "docview-save-archive-" + scope);
        using var lockedStage = new StageLock();
        Directory.CreateDirectory(incoming); Directory.CreateDirectory(attempts);
        string path = Path.Combine(incoming, "source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 2);
        byte[] originalHash = SHA256.HashData(await File.ReadAllBytesAsync(path, token));
        string secondPath = Path.Combine(incoming, "second.tif");
        byte[]? secondHash = null;
        if (files == 2)
        {
            if (malformedLast) await File.WriteAllBytesAsync(secondPath, [1, 2, 3, 4], token);
            else FixtureCorpus.WriteTiff(secondPath, 80, 112, 2);
            secondHash = SHA256.HashData(await File.ReadAllBytesAsync(secondPath, token));
        }
        int publications = 0, reviews = 0;
        var options = new StandDocumentSaveRuntimeOptions(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            Path.Combine(temporary, "docview-editing-" + scope), archive, 1, 1,
            new(true, [new(1, true, false, [])], [1], [1]), Path.Combine(temporary, "docview-save-simulator-" + scope),
            Path.Combine(temporary, "docview-save-journal-" + scope), Path.Combine(temporary, "docview-save-artifacts-" + scope))
        {
            Fault = (point, _, _) =>
            {
                if (point == StandSaveFaultPoint.CatalogPublished)
                { publications++; if (lostReply) throw new IOException("Injected reply loss."); }
                if (point == StandSaveFaultPoint.PersonsPublished && cleanupBlocked)
                    lockedStage.Hold(Directory.GetFiles(Path.Combine(archive, "Temp"), "*.TIF").Single());
                return Task.CompletedTask;
            }
        };
        AcquisitionRequest capture; using var diagnostics = new SafeDiagnostics();
        var sourceId = Guid.NewGuid();
        var deliveryStore = new RecoveryCasStore(new FileDeliveryAttemptStore(attempts));
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, diagnostics, token))
        await using (var source = new DirectoryIncomingFileSource(incoming, IncomingFolderKind.SystemFolder, sourceId))
        await using (var delivery = new DeliveryCoordinator(deliveryStore))
        {
            var listed = (await source.ListAsync(null, token)).Items;
            Assert.Equal(files, listed.Length);
            // Captured order intentionally differs from alphabetical directory order.
            var ordered = listed.OrderBy(file => file.RelativeName == "source.tif" ? 0 : 1).ToImmutableArray();
            capture = new(Guid.NewGuid(), 1, AcquisitionMode.NewDocument, null, ordered);
            var consumer = new SingleFileAcquisitionSaveConsumer(runtime.Artifacts, runtime.Saves, 1, DocumentSaveBackend.SimulatorArchive,
                async (request, held, cancellation) =>
                {
                    reviews++;
                    var input = new DocumentPropertyDraft(new(1, "", "", new(2026, 10, 5), false, ""), false, true, [1]);
                    var services = new DocumentSaveDialogServices(runtime.CreationTypes)
                    { CaptureSource = new(request.IntentId, held, EditingOutputFormat.Tiff) };
                    await using var model = new DocumentSaveViewModel(runtime.CreationReview, runtime.Saves, new ReviewInteraction(),
                        1, 1, runtime.Context, DocumentSaveBackend.SimulatorArchive, input, services, NullLogger<DocumentSaveViewModel>.Instance);
                    await model.LoadDefaultsCommand.ExecuteAsync().WaitAsync(cancellation);
                    await model.RefreshTypeCommand.ExecuteAsync().WaitAsync(cancellation);
                    model.UpdateInput(input);
                    await model.ReviewRequisitesCommand.ExecuteAsync().WaitAsync(cancellation);
                    Assert.True(model.RequisitesAccepted, model.Status);
                    await model.SaveCommand.ExecuteAsync().WaitAsync(cancellation);
                    Assert.Equal(DocumentSaveDialogState.Captured, model.State); Assert.Null(model.Result);
                    Assert.Equal(0, publications); Assert.NotNull(model.CapturedRequest);
                    Assert.Equal(request.IntentId, model.CapturedRequest.OperationId); Assert.Equal(held, model.CapturedRequest.Source);
                    return model.CapturedRequest;
                });
            var workflow = new AcquisitionWorkflow(source, consumer, delivery);
            var first = await workflow.ImportAsync(capture, token);
            if (malformedLast)
            {
                Assert.Equal(DeliveryState.NotStarted, first.State); Assert.Equal(0, publications); Assert.Equal(1, reviews);
                Assert.Equal(first, await workflow.ImportAsync(capture, token));
                Assert.Equal(originalHash, SHA256.HashData(await File.ReadAllBytesAsync(path, token)));
                Assert.Equal(secondHash, SHA256.HashData(await File.ReadAllBytesAsync(secondPath, token)));
                var failedJournal = new ProcessDocumentSaveJournal(options.WorkerExecutable, NullLogger<ProcessDocumentSaveJournal>.Instance, options.JournalRoot);
                Assert.Equal(DocumentSavePhase.Aborted, (await failedJournal.ReadAsync(capture.IntentId, token))!.Phase);
                deliveryStore.RejectTerminal = true;
                Assert.Equal(DeliveryState.Unknown, (await workflow.ReconcileAsync(capture, token)).State);
                Assert.False((await deliveryStore.ReadAsync(capture.IntentId, token))!.VerifiedNotStarted);
                deliveryStore.RejectTerminal = false;
                var terminal = await workflow.ReconcileAsync(capture, token);
                Assert.Equal(DeliveryState.NotStarted, terminal.State); Assert.Equal(DeliveryIssue.Cancelled, terminal.Issue);
                Assert.True((await deliveryStore.ReadAsync(capture.IntentId, token))!.VerifiedNotStarted);
                await using var restarted = new DeliveryCoordinator(new FileDeliveryAttemptStore(attempts));
                var recovered = await new AcquisitionWorkflow(source, consumer, restarted).ReconcileAsync(capture, token);
                Assert.Equal(terminal, recovered);
                Assert.Equal(terminal, await new AcquisitionWorkflow(source, consumer, restarted).ImportAsync(capture, token));
                foreach (var invalid in new[] { capture with { IntentId = Guid.NewGuid() }, capture with { ActorId = 2 }, capture with { Files = [capture.Files[0] with { Version = "changed" }] } })
                    Assert.Null((await consumer.ReconcileWithEvidenceAsync(invalid, token)).TerminalEvidence);
                var wrongBackend = new SingleFileAcquisitionSaveConsumer(runtime.Artifacts, runtime.Saves, 1, DocumentSaveBackend.NativeArchive, (_, _, _) => throw new InvalidOperationException());
                Assert.Null((await wrongBackend.ReconcileWithEvidenceAsync(capture, token)).TerminalEvidence);
                Assert.Equal(DeliveryState.Unknown, (await new AcquisitionWorkflow(source, wrongBackend, restarted).ReconcileAsync(capture, token)).State);
                Assert.Equal(1, reviews); Assert.Equal(0, publications);
                Assert.False((await failedJournal.ReadAsync(capture.IntentId, token))!.CleanupPending);
                return;
            }
            Assert.True(first.State == (lostReply || cleanupBlocked ? DeliveryState.Unknown : DeliveryState.Accepted), $"State={first.State}; Issue={first.Issue}; Reviews={reviews}; Publications={publications}; {string.Join(';', diagnostics.Values)}");
            if (cleanupBlocked) Assert.Equal(DeliveryIssue.CleanupFailed, first.Issue);
            if (cleanupBlocked)
            {
                var retainedJournal = new ProcessDocumentSaveJournal(options.WorkerExecutable, NullLogger<ProcessDocumentSaveJournal>.Instance, options.JournalRoot);
                var pendingCleanup = Assert.Single(await retainedJournal.ReadPendingAsync(16, token));
                Assert.Equal(capture.IntentId, pendingCleanup.OperationId); Assert.True(pendingCleanup.CleanupPending);
                Assert.Equal(DocumentSavePhase.Completed, pendingCleanup.Phase);
            }
            Assert.True(first.IsValidFor(capture.IntentId));
            var repeated = await workflow.ImportAsync(capture, token);
            Assert.Equal(first.State, repeated.State); Assert.Equal(1, reviews); Assert.Equal(1, publications);
            lockedStage.Dispose();
        }

        // Original name becomes unavailable. Restarted recovery must use only the original B13 journal/probe.
        string moved = path + ".retained"; File.Move(path, moved);
        await using (var runtime = await StandDocumentSaveRuntime.OpenAsync(options, NullLoggerFactory.Instance, token))
        await using (var source = new DirectoryIncomingFileSource(incoming, IncomingFolderKind.SystemFolder, sourceId))
        await using (var delivery = new DeliveryCoordinator(new FileDeliveryAttemptStore(attempts)))
        {
            var consumer = new SingleFileAcquisitionSaveConsumer(runtime.Artifacts, runtime.Saves, 1, DocumentSaveBackend.SimulatorArchive,
                (_, _, _) => throw new InvalidOperationException("Recovery must not review or import again."));
            var changed = capture with { Files = [capture.Files[0] with { Version = "changed" }] };
            Assert.Equal(DeliveryState.Unknown, (await consumer.ReconcileAsync(changed, token)).State);
            Assert.Equal(DeliveryState.Unknown, (await consumer.ReconcileAsync(capture with { ActorId = 2 }, token)).State);
            var native = new SingleFileAcquisitionSaveConsumer(runtime.Artifacts, runtime.Saves, 1, DocumentSaveBackend.NativeArchive,
                (_, _, _) => throw new InvalidOperationException());
            Assert.Equal(DeliveryState.Unknown, (await native.ReconcileAsync(capture, token)).State);
            if (lostReply)
            {
                Assert.Equal(DeliveryState.Unknown, (await consumer.ReconcileAsync(capture, token)).State);
                var review = await runtime.Saves.ReadCompletionAsync(capture.IntentId, token);
                var finished = await runtime.Saves.ContinueCompletionAsync(new(Guid.NewGuid(), review, []), token);
                Assert.True(finished.IsComplete); Assert.False(finished.CanCheckpointNativeSource);
            }
            var recovered = await new AcquisitionWorkflow(source, consumer, delivery).ReconcileAsync(capture, token);
            Assert.Equal(DeliveryState.Accepted, recovered.State); Assert.Equal(DeliveryIssue.None, recovered.Issue);
            Assert.True(recovered.IsValidFor(capture.IntentId));
            Assert.Equal(1, publications); Assert.Equal(1, reviews);
            var journal = new ProcessDocumentSaveJournal(options.WorkerExecutable, NullLogger<ProcessDocumentSaveJournal>.Instance, options.JournalRoot);
            var entry = await journal.ReadAsync(capture.IntentId, token);
            Assert.Equal(DocumentSaveAcquisitionCorrelation.Fingerprint(capture), entry!.AcquisitionFingerprint);
            Assert.Equal(DocumentSavePhase.Completed, entry.Phase);
            Assert.False(entry.CleanupPending); Assert.Empty(await journal.ReadPendingAsync(16, token));
            Assert.NotNull(entry.AcquisitionRecoveryEnvelope);
            Assert.Equal(DocumentSaveAcquisitionCorrelation.Fingerprint(capture),
                DocumentSaveAcquisitionCorrelation.Fingerprint(ProtectedAcquisitionCapture.Recover(entry)));
            Assert.DoesNotContain("source.tif", entry.AcquisitionRecoveryEnvelope);
            Assert.Throws<DocumentSaveOperationException>(() => ProtectedAcquisitionCapture.Recover(entry with { ActorId = 2 }));
            Assert.Equal(files * 2, entry.Artifact!.Pages);
            if (files == 2)
            {
                Assert.Equal(secondHash, SHA256.HashData(await File.ReadAllBytesAsync(secondPath, token)));
                var content = await ((IDocumentContentReader)runtime.Boundary).ReadAsync(runtime.Context, entry.Identities!.DocumentId, token);
                var image = Assert.Single(content!.Images);
                var access = (await runtime.EditingAccess.ReadAsync(runtime.Context, image, token)).Access;
                Assert.NotNull(access);
                await using var combined = await runtime.Artifacts.OpenSourceAsync(access!, token);
                Assert.Equal([64, 64, 80, 80], combined.NativePages.Select(page => (int)page.Width).ToArray());
            }
        }
        using var retained = new FileStream(moved, FileMode.Open, FileAccess.Read, FileShare.None);
        Assert.Equal(originalHash, await SHA256.HashDataAsync(retained, token));
        // Private durable catalog/journal/evidence deliberately retained, never committed or recursively erased.
    }

    private sealed class SafeDiagnostics : ILoggerFactory, ILogger
    {
        public List<string> Values { get; } = [];
        public ILogger CreateLogger(string categoryName) => this;
        public void AddProvider(ILoggerProvider provider) => throw new NotSupportedException();
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (id.Id is not (2302 or 2303) || state is not IEnumerable<KeyValuePair<string, object?>> fields) return;
            lock (Values) foreach (var field in fields)
                if (field.Value is Enum || field.Key == "ExceptionType") Values.Add($"{field.Key}={field.Value}");
        }
    }
    private sealed class ReviewInteraction : IDocumentSaveInteraction
    {
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new InvalidOperationException("Captured input cannot be substituted.");
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
    }
    private sealed class StageLock : IDisposable
    {
        private FileStream? stream;
        public void Hold(string path) => stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        public void Dispose() { stream?.Dispose(); stream = null; }
    }
    private sealed class RecoveryCasStore(IDeliveryAttemptStore inner) : IDeliveryAttemptStore
    {
        internal bool RejectTerminal;
        public ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token) => inner.ReadAsync(id, token);
        public ValueTask<bool> CreateAsync(DeliveryAttempt value, CancellationToken token) => inner.CreateAsync(value, token);
        public ValueTask<bool> ReplaceAsync(DeliveryAttempt before, DeliveryAttempt after, CancellationToken token) =>
            RejectTerminal && after.VerifiedNotStarted ? ValueTask.FromResult(false) : inner.ReplaceAsync(before, after, token);
    }
}
