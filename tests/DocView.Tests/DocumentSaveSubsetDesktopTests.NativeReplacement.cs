using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed partial class DocumentSaveSubsetDesktopTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeDurableSecondFenceSurvivesRestartAndRetainsUnknownUntilExactTerminal(bool rejectedBeforeAdmission)
    {
        // Actual private worker/journal/artifact ownership; synthetic journal transitions, no SQL or archive dispatch.
        var recorder = new RetentionRecorder();
        await using var fixture = await PreparedSubset.OpenAsync(persistence: recorder);
        string root = Path.Combine(Path.GetTempPath(), "DocView-native-second-" + Guid.NewGuid().ToString("N"));
        string journalRoot = Path.Combine(Path.GetTempPath(), "docview-save-journal-" + Guid.NewGuid().ToString("N"));
        string artifactRoot = Path.Combine(Path.GetTempPath(), "docview-save-artifacts-" + Guid.NewGuid().ToString("N"));
        string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            Directory.CreateDirectory(root);
            string input = Path.Combine(root, "authored.tif");
            DocView.ImagingFixtures.FixtureCorpus.WriteTiff(input, 64, 96, 1);
            await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "work"), worker, new NoLocations(), NullLogger<ProcessEditingArtifactProvider>.Instance);
            using var choice = provider.RegisterImport(input);
            await using var source = await provider.OpenImportAsync(choice.Selection, deadline.Token);
            var artifact = new DocumentSaveArtifact(source.Id, source.PreferredOutput, source.NativePages.Length, source.Bytes, source.Sha256);
            var capture = recorder.Capture! with { RetentionOperationId = Guid.NewGuid(), Remainder = artifact,
                First = recorder.Capture!.First with { Artifact = recorder.Capture.First.Artifact! with { Format = artifact.Format } } };
            var journal = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, journalRoot);
            var artifacts = new ProcessDocumentSaveArtifactStore(provider, worker, NullLogger<ProcessDocumentSaveArtifactStore>.Instance, artifactRoot);
            var persistence = new NativeDocumentSaveRemainderPersistence(journal, artifacts, 1);
            await persistence.RetainAsync(capture, deadline.Token);
            await CompleteSyntheticFirst(journal, capture.First, deadline.Token);
            var second = new DocumentSaveRemainderSecondCapture(Guid.NewGuid(), artifact, capture.Source.Baseline)
            { NativeParameters = new(true, new DateTime(2026, 10, 25, 14, 15, 16, DateTimeKind.Local)) };
            await persistence.PinSecondAsync(capture, second, deadline.Token);
            var reopened = new NativeDocumentSaveRemainderPersistence(new ProcessDocumentSaveJournal(worker,
                NullLogger<ProcessDocumentSaveJournal>.Instance, journalRoot), artifacts, 1);
            var observed = await reopened.VerifyAsync(capture, deadline.Token);
            Assert.Equal(second.OperationId, observed.Second!.OperationId);
            Assert.Equal(second.NativeParameters, observed.Second.NativeParameters);
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => reopened.ReleaseAsync(capture, deadline.Token));
            Assert.Equal(DocumentSaveRemainderPersistenceState.Sealed, (await reopened.VerifyAsync(capture, deadline.Token)).State);
            if (rejectedBeforeAdmission)
            {
                var rejection = new DocumentSaveResult(second.OperationId, DocumentSaveOutcome.Rejected,
                    DocumentSavePhase.Accepted, null, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.None,
                    DocumentSaveIssue.Conflict, [])
                { Backend = DocumentSaveBackend.NativeArchive };
                await reopened.ObserveSecondRejectionAsync(capture, second, rejection, deadline.Token);
                Assert.True((await journal.ReadAsync(second.OperationId, deadline.Token))!.NoDispatchRejection);
                // Conditional allocation fence rejects any later normal coordinator admission under the same identity.
                await Assert.ThrowsAsync<InvalidDataException>(() => journal.WriteAsync(SecondEntry(second, capture.First.ArchiveId), null, deadline.Token));
                Assert.NotNull((await reopened.VerifyAsync(capture, deadline.Token)).Second!.PreAdmissionRejection);
            }
            else
            {
                var accepted = SecondEntry(second, capture.First.ArchiveId);
                await journal.WriteAsync(accepted, null, deadline.Token);
                var prepared = accepted with { Revision = 1, Phase = DocumentSavePhase.Prepared, Artifact = artifact };
                await journal.WriteAsync(prepared, 0, deadline.Token);
                var staged = prepared with { Revision = 2, Phase = DocumentSavePhase.Staged, StageToken = Guid.NewGuid() };
                await journal.WriteAsync(staged, 1, deadline.Token);
                var unknown = staged with { Revision = 3, Phase = DocumentSavePhase.DispatchIntent };
                await journal.WriteAsync(unknown, 2, deadline.Token);
                await Assert.ThrowsAsync<DocumentSaveOperationException>(() => reopened.ReleaseAsync(capture, deadline.Token));
                // Synthetic proven-no-effects terminal; this test never executes or retries a save.
                await journal.WriteAsync(unknown with { Revision = 4, Phase = DocumentSavePhase.Aborted, AbortIssue = DocumentSaveIssue.Cancelled }, 3, deadline.Token);
            }
            await reopened.ReleaseAsync(capture, deadline.Token);
            await reopened.ReleaseAsync(capture, deadline.Token);
            Assert.Equal(DocumentSaveRemainderPersistenceState.Released, (await reopened.VerifyAsync(capture, deadline.Token)).State);
            Assert.True(File.Exists(input));
        }
        finally
        {
            foreach (string owned in new[] { root, journalRoot, artifactRoot })
            {
                Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(owned), StringComparison.OrdinalIgnoreCase);
                if (Directory.Exists(owned)) Directory.Delete(owned, true);
            }
        }
    }

    private static DocumentSaveJournalEntry SecondEntry(DocumentSaveRemainderSecondCapture second, int archiveId) =>
        new(second.OperationId, 0, 1, DocumentSaveMode.ReplaceImage, archiveId, second.Baseline.Image.DocumentId,
            second.Baseline.Image.ImageId, DocumentSavePhase.Accepted, null, null, null,
            DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.None)
        { Backend = DocumentSaveBackend.NativeArchive, ExpectedImage = new(second.Baseline.Image.PrintedFormId, second.Baseline.Image.OriginalStorageId, second.NativeParameters?.IsMain == true) };

    private static async Task CompleteSyntheticFirst(ProcessDocumentSaveJournal journal, DocumentSaveJournalEntry first, CancellationToken token)
    {
        var current = first with { Revision = 0, Phase = DocumentSavePhase.Accepted, Artifact = null };
        await journal.WriteAsync(current, null, token);
        foreach (var phase in new[] { DocumentSavePhase.Prepared, DocumentSavePhase.Staged, DocumentSavePhase.DispatchIntent,
                     DocumentSavePhase.ServerReturned, DocumentSavePhase.ContentConfirmed, DocumentSavePhase.Finalized, DocumentSavePhase.Completed })
        {
            var next = current with { Revision = current.Revision + 1, Phase = phase,
                Artifact = first.Artifact,
                StageToken = phase >= DocumentSavePhase.Staged ? current.StageToken ?? Guid.NewGuid() : null,
                Identities = phase >= DocumentSavePhase.ServerReturned ? new(701, 702) : null,
                Completed = phase >= DocumentSavePhase.Finalized ? first.Required : DocumentSaveRequiredSteps.None };
            await journal.WriteAsync(next, current.Revision, token); current = next;
        }
    }
}
