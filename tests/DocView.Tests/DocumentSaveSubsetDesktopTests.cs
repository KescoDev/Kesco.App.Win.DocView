using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable subset composition checks, with real Application graph/preparation/copy ownership and deterministic dependency faults.</summary>
public sealed partial class DocumentSaveSubsetDesktopTests
{
    [Fact]
    public async Task NativeWorkerJournalPreservesFailedCopyIntentAcrossRestartWithoutReplayingOrPollutingSaveInventory()
    {
        var recorded = new RetentionRecorder();
        await using var fixture = await PreparedSubset.OpenAsync(persistence: recorded);
        string root = Path.Combine(Path.GetTempPath(), "DocView-A-NativeRemainder-" + Guid.NewGuid().ToString("N"));
        string journalRoot = Path.Combine(Path.GetTempPath(), "docview-save-journal-" + Guid.NewGuid().ToString("N"));
        string artifactRoot = Path.Combine(Path.GetTempPath(), "docview-save-artifacts-" + Guid.NewGuid().ToString("N"));
        string worker = Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe");
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await using var provider = new ProcessEditingArtifactProvider(Path.Combine(root, "work"), worker, new NoLocations(),
                NullLogger<ProcessEditingArtifactProvider>.Instance);
            var journal = new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, journalRoot);
            var artifacts = new ProcessDocumentSaveArtifactStore(provider, worker, NullLogger<ProcessDocumentSaveArtifactStore>.Instance, artifactRoot);
            var first = new NativeDocumentSaveRemainderPersistence(journal, artifacts, 1);
            // The captured fixture token is deliberately absent from this real provider: intent must survive that copy failure.
            Assert.NotNull(await Record.ExceptionAsync(() => first.RetainAsync(recorded.Capture!, deadline.Token)));
            var reopened = new NativeDocumentSaveRemainderPersistence(
                new ProcessDocumentSaveJournal(worker, NullLogger<ProcessDocumentSaveJournal>.Instance, journalRoot), artifacts, 1);
            var pending = Assert.Single(await reopened.ReadPendingAsync(deadline.Token));
            Assert.Equal(DocumentSaveRemainderPersistenceState.Intent, pending.State);
            Assert.Equal(fixture.Operation, pending.Capture.First.OperationId);
            Assert.Empty(await journal.ReadPendingAsync(256, deadline.Token));
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => reopened.RetainAsync(recorded.Capture!, deadline.Token));
            Assert.Equal(DocumentSaveRemainderPersistenceState.Intent, Assert.Single(await reopened.ReadPendingAsync(deadline.Token)).State);
            var foreign = new NativeDocumentSaveRemainderPersistence(journal, artifacts, 2);
            Assert.Empty(await foreign.ReadPendingAsync(deadline.Token));
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => foreign.RetainAsync(recorded.Capture!, deadline.Token));
            string sourcePath = Path.Combine(root, "synthetic.tif");
            Directory.CreateDirectory(root);
            DocView.ImagingFixtures.FixtureCorpus.WriteTiff(sourcePath, 64, 96, 1);
            using var choice = provider.RegisterImport(sourcePath);
            await using var source = await provider.OpenImportAsync(choice.Selection, deadline.Token);
            var actual = new DocumentSaveArtifact(source.Id, source.PreferredOutput, source.NativePages.Length, source.Bytes, source.Sha256);
            var sealedCapture = recorded.Capture! with
            {
                RetentionOperationId = Guid.NewGuid(), Remainder = actual,
                First = recorded.Capture!.First with { Artifact = recorded.Capture.First.Artifact! with { Format = actual.Format } }
            };
            await reopened.RetainAsync(sealedCapture, deadline.Token);
            Assert.Equal(DocumentSaveRemainderPersistenceState.Sealed, (await reopened.VerifyAsync(sealedCapture, deadline.Token)).State);
            await source.DisposeAsync(); // The companion survives temporary source-provider ownership.
            await using var working = await reopened.OpenAsync(sealedCapture, deadline.Token);
            Assert.NotEqual(actual.Token, working.Id); Assert.Equal(actual.Sha256, working.Sha256);
            Assert.Equal(2, (await reopened.ReadPendingAsync(deadline.Token)).Length);
            Assert.Empty(await journal.ReadPendingAsync(256, deadline.Token));
            // A durable companion is insufficient cleanup authority while the first save fence is absent.
            await Assert.ThrowsAsync<DocumentSaveOperationException>(() => reopened.ReleaseAsync(sealedCapture, deadline.Token));
            Assert.Equal(DocumentSaveRemainderPersistenceState.Sealed, (await reopened.VerifyAsync(sealedCapture, deadline.Token)).State);
            var accepted = sealedCapture.First with { Artifact = null, Phase = DocumentSavePhase.Accepted, Revision = 0 };
            await journal.WriteAsync(accepted, null, deadline.Token);
            var prepared = sealedCapture.First with { Revision = 1 };
            await journal.WriteAsync(prepared, 0, deadline.Token);
            await journal.WriteAsync(prepared with { Revision = 2, Phase = DocumentSavePhase.Aborted, AbortIssue = DocumentSaveIssue.Cancelled }, 1, deadline.Token);
            await reopened.ReleaseAsync(sealedCapture, deadline.Token);
            await reopened.ReleaseAsync(sealedCapture, deadline.Token); // Exact proven cleanup is idempotent, never another save.
            Assert.Equal(DocumentSaveRemainderPersistenceState.Released, (await reopened.VerifyAsync(sealedCapture, deadline.Token)).State);
            Assert.Single(await reopened.ReadPendingAsync(deadline.Token));
            Assert.True(File.Exists(sourcePath));
            Assert.Equal(actual.Sha256, working.Sha256); // An independent working copy survives companion cleanup.
        }
        finally
        {
            foreach (var ownedRoot in new[] { root, journalRoot, artifactRoot })
            {
                Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(ownedRoot), StringComparison.OrdinalIgnoreCase);
                if (Directory.Exists(ownedRoot)) Directory.Delete(ownedRoot, true);
            }
        }
    }
    private sealed class NoLocations : IArchiveLocationProvider
    {
        public Task<IReadOnlyList<ArchiveImageLocation>?> ReadAsync(DocumentReadContext context, int documentId, int imageId, CancellationToken token) =>
            throw new InvalidOperationException("Remainder recovery must not discover or reopen an archive source.");
    }
    [Fact]
    public async Task NativeSubsetPersistsCompanionBeforeAcknowledgingSelectedOutputAndTransfersOnlySelectedLease()
    {
        var persistence = new RetentionRecorder();
        await using var fixture = await PreparedSubset.OpenAsync(releasePreparation: false, persistence: persistence);
        var capture = Assert.IsType<DocumentSaveRemainderPersistenceCapture>(persistence.Capture);
        Assert.Equal(DocumentSaveBackend.NativeArchive, capture.First.Backend);
        Assert.Equal(fixture.Operation, capture.First.OperationId);
        Assert.NotEqual(capture.First.Artifact!.Token, capture.Remainder.Token);
        Assert.Equal(DocumentSavePhase.Prepared, capture.First.Phase);
        var verifier = new NativeVerifier();
        await fixture.Preparation.TransferNativeForShutdownAsync(fixture.Journal, verifier, default);
        fixture.PreparationReleased = true;
        Assert.Equal(1, fixture.Remainders.PendingCount);
        Assert.Single(fixture.Data.Leases, lease => lease.Disposed);
        Assert.Equal(0, persistence.Releases);
        await fixture.Remainders.DiscardAsync(fixture.Operation, default); fixture.Released = true;
        Assert.Equal(1, persistence.Releases);
    }

    [Theory]
    [InlineData("Backend")]
    [InlineData("Actor")]
    [InlineData("Artifact")]
    [InlineData("Phase")]
    public async Task NativeDurableCaptureRejectsForeignAuthorityOrChangedFirstFence(string fault)
    {
        var persistence = new RetentionRecorder();
        await using var fixture = await PreparedSubset.OpenAsync(persistence: persistence);
        var capture = persistence.Capture!;
        var changed = fault switch
        {
            "Backend" => capture with { First = capture.First with { Backend = DocumentSaveBackend.SimulatorArchive } },
            "Actor" => capture with { First = capture.First with { ActorId = 2 } },
            "Artifact" => capture with { Remainder = capture.First.Artifact! },
            _ => capture with { First = capture.First with { Phase = DocumentSavePhase.DispatchIntent } }
        };
        if (fault == "Phase") Assert.Throws<InvalidDataException>(changed.Validate);
        else Assert.ThrowsAny<ArgumentException>(changed.Validate);
        capture.Validate();
    }

    private sealed class NativeVerifier : IDurableDocumentSaveArtifactVerifier
    {
        public Task VerifyAsync(Guid id, DocumentSaveArtifact artifact, CancellationToken token) => Task.CompletedTask;
    }
    private sealed class RetentionRecorder : IDocumentSaveRemainderPersistence
    {
        internal DocumentSaveRemainderPersistenceCapture? Capture;
        internal int Releases;
        public Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
        { capture.Validate(); Capture = capture; return Task.CompletedTask; }
        public Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token) =>
            Task.FromResult(ImmutableArray<DocumentSaveRemainderPersistenceRecord>.Empty);
        public Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) =>
            Task.FromResult(new DocumentSaveRemainderPersistenceRecord(capture, DocumentSaveRemainderPersistenceState.Sealed));
        public Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token) => throw new NotSupportedException();
        public Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token) => throw new NotSupportedException();
        public Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, DocumentSaveResult rejection, CancellationToken token) => throw new NotSupportedException();
        public Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token)
        { Releases++; return Task.CompletedTask; }
    }
    [Theory]
    [InlineData("Missing")]
    [InlineData("Changed")]
    [InlineData("Unsealed")]
    public async Task ShutdownHandoffRequiresExactSealedStageAndRetainsOwnershipUntilVerified(string fault)
    {
        await using var fixture = await PreparedSubset.OpenAsync(stand: true, releasePreparation: false);
        var actual = fixture.Journal.Entry! with { Phase = DocumentSavePhase.DispatchIntent, Identities = null, Completed = 0 };
        fixture.Journal.Entry = fault == "Missing" ? null : fault == "Changed" ? actual with { ActorId = 2 } : actual;
        var verifier = new StageVerifier { Fail = fault == "Unsealed" };
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Preparation.TransferStandSubsetsForShutdownAsync(fixture.Journal, verifier, default));
        Assert.All(fixture.Data.Leases, lease => Assert.False(lease.Disposed)); Assert.Equal(1, fixture.Remainders.PendingCount);
        fixture.Journal.Entry = actual; verifier.Fail = false;
        await fixture.Preparation.TransferStandSubsetsForShutdownAsync(fixture.Journal, verifier, default); fixture.PreparationReleased = true;
        Assert.Equal(fault == "Unsealed" ? 2 : 1, verifier.Calls);
        Assert.Equal(1, fixture.Data.Leases.Count(lease => lease.Disposed)); Assert.Equal(1, fixture.Remainders.PendingCount);
        Assert.Same(actual, fixture.Journal.Entry); // No journal write, completion or dispatch occurred.
        fixture.Journal.Entry = actual with { Phase = DocumentSavePhase.Completed, Identities = new(11, 12), Completed = actual.Required };
    }

    [Fact]
    public async Task StandShutdownHandoffNeverAdoptsNativePreparation()
    {
        await using var fixture = await PreparedSubset.OpenAsync(releasePreparation: false);
        var verifier = new StageVerifier { Fail = true };
        await fixture.Preparation.TransferStandSubsetsForShutdownAsync(fixture.Journal, verifier, default);
        Assert.Equal(0, verifier.Calls); Assert.All(fixture.Data.Leases, lease => Assert.False(lease.Disposed));
    }

    private sealed class StageVerifier : IDocumentSaveStageVerifier
    {
        internal int Calls; internal bool Fail;
        public Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Calls++; if (Fail) throw new IOException("Injected unsealed stage"); return Task.CompletedTask; }
    }
    [Theory]
    [InlineData("Missing")]
    [InlineData("Changed")]
    [InlineData("Unsealed")]
    [InlineData("ExpectedImage")]
    public async Task FullCaptureShutdownNeedsExactIndependentlySealedStageBeforeReleasingItsOnlyOutput(string fault)
    {
        await using var fixture = await PreparedSubset.OpenAsync(stand: true, releasePreparation: false, retainRemainder: false);
        var actual = fixture.Journal.Entry! with { Phase = DocumentSavePhase.DispatchIntent, Identities = null, Completed = 0 };
        fixture.Journal.Entry = fault switch
        {
            "Missing" => null,
            "Changed" => actual with { Artifact = actual.Artifact! with { Bytes = actual.Artifact!.Bytes + 1 } },
            "ExpectedImage" => actual with { ExpectedImage = new(null, 0, false) },
            _ => actual
        };
        var verifier = new StageVerifier { Fail = fault == "Unsealed" };
        await Assert.ThrowsAnyAsync<Exception>(() => fixture.Preparation.TransferStandSubsetsForShutdownAsync(fixture.Journal, verifier, default));
        Assert.Equal(0, fixture.Remainders.PendingCount); Assert.All(fixture.Data.Leases, lease => Assert.False(lease.Disposed));
        fixture.Journal.Entry = actual; verifier.Fail = false;
        await fixture.Preparation.TransferStandSubsetsForShutdownAsync(fixture.Journal, verifier, default); fixture.PreparationReleased = true;
        Assert.Single(fixture.Data.Leases, lease => lease.Disposed); Assert.Same(actual, fixture.Journal.Entry);
    }
    [Fact]
    public async Task DesktopCaptureRejectsOldRevisionWholeGraphAndKeepsCapturedStableIds()
    {
        var scheduler = new ConcurrentExclusiveSchedulerPair(TaskScheduler.Default, 1);
        try
        {
            await Task.Factory.StartNew(async () =>
            {
                var data = new EditingFixture();
                await using var registry = new DocumentEditingOwnerRegistry(data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
                await using var host = new DocumentEditingHostService(registry, new DiscardDraft(), NullLogger<DocumentEditingHostService>.Instance);
                var lease = await host.AcquireAsync(new(data.Origin, data.Image), default);
                await using var editor = new DocumentEditorViewModel(lease, NullLogger<DocumentEditorViewModel>.Instance);
                await WaitEditorAsync(editor, () => editor.CanEdit);
                var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(data.Properties), data.Content,
                    NullLogger<DocumentEditingAccessService>.Instance);
                var baseline = (await access.ReadAsync(data.Origin, data.Image, default)).Access!;
                var original = editor.State!.Graph; var first = original.Pages[0].Id;
                var selection = new DocumentSaveSelection(original.Format, [first], []) { RetainPageRemainder = true };
                var capture = editor.CaptureArchiveSubset(baseline, original.Revision, selection);
                Assert.Equal(first, Assert.Single(capture.Selection.EditingPages)); Assert.Equal(original.Revision, capture.Source.GraphRevision);
                Assert.Throws<ArgumentException>(() => editor.CaptureArchiveSubset(baseline, original.Revision,
                    selection with { EditingPages = original.Pages.Select(page => page.Id).ToImmutableArray() }));
                editor.SetSelection([first]); await editor.RotateClockwiseCommand.ExecuteAsync();
                await WaitEditorAsync(editor, () => editor.CanEdit && editor.State!.Graph.Revision > original.Revision);
                Assert.Throws<InvalidOperationException>(() => editor.CaptureArchiveSubset(baseline, original.Revision, selection));
                var fresh = editor.CaptureArchiveSubset(baseline, editor.State!.Graph.Revision, selection);
                Assert.Equal(first, Assert.Single(fresh.Selection.EditingPages)); Assert.Equal(1, editor.Pages[0].Transform.QuarterTurns);
                Assert.Equal(0, data.RenderCalls); Assert.True((await host.PrepareShutdownAsync(default)).Allowed);
            }, CancellationToken.None, TaskCreationOptions.None, scheduler.ExclusiveScheduler).Unwrap().WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally { scheduler.Complete(); await scheduler.Completion.WaitAsync(TimeSpan.FromSeconds(5)); }
    }

    private static async Task WaitEditorAsync(DocumentEditorViewModel editor, Func<bool> ready)
    {
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Observe(object? sender, System.ComponentModel.PropertyChangedEventArgs args) { if (ready()) changed.TrySetResult(); }
        editor.PropertyChanged += Observe;
        try { if (!ready()) await changed.Task.WaitAsync(TimeSpan.FromSeconds(3)); }
        finally { editor.PropertyChanged -= Observe; }
    }
    private sealed class DiscardDraft : IEditingDraftInteraction
    {
        public Task<EditingDraftChoice> ReviewAsync(EditingDraftReview review, CancellationToken token) => Task.FromResult(EditingDraftChoice.Discard);
    }

    [Theory]
    [InlineData("", "")]
    [InlineData("0", "1")]
    [InlineData("2", "1")]
    [InlineData("1", "99")]
    [InlineData("1", "3")]
    public void InvalidOrWholeRangeCannotAcceptAndRawTextRemains(string from, string to)
    {
        var source = Snapshot(); var chooser = new DocumentSavePageSelectionViewModel(source, source.Pages[0].Id, []);
        chooser.SetRange(from, to);
        Assert.False(chooser.CanAccept); Assert.Equal(from, chooser.From); Assert.Equal(to, chooser.To);
        Assert.Throws<InvalidOperationException>(() => chooser.Capture(EditingOutputFormat.Pdf));
        Assert.Equal(7, source.Revision); Assert.True(source.IsDirty);
    }

    [Theory]
    [InlineData("")]
    [InlineData("1,0")]
    [InlineData("1,4")]
    [InlineData("1-2-3")]
    [InlineData("1-3")]
    public void InvalidOrAllMultipleDoesNotClipOrSave(string value)
    {
        var source = Snapshot(); var chooser = new DocumentSavePageSelectionViewModel(source, source.Pages[0].Id, []);
        chooser.ChooseMultipleMode(true); chooser.SetMultipleText(value);
        Assert.Equal(value, chooser.MultipleText); Assert.False(chooser.CanAccept);
    }

    [Fact]
    public void ChosenNumbersResolveOnceInIncludedOrderAndPreserveSplitAnnotationsTransformsAndExclusion()
    {
        var source = Snapshot(); var first = source.Pages[0]; var third = source.Pages[2];
        var excluded = source.Pages[3];
        var note = new EditingAnnotation(Guid.NewGuid(), 0, EditingAnnotationKind.Note, new(20, 30, 100, 60),
            Style: new(0xff000000, 0xffffff00, Font: new("Arial", 10)), Text: "Synthetic retained note", CanEdit: true);
        var restNote = note with { Id = Guid.NewGuid(), Text = "Synthetic remainder note" };
        var marks = ImmutableDictionary<Guid, EditingPageAnnotations>.Empty
            .Add(first.Id, new(first.Id, [note], false)).Add(third.Id, new(third.Id, [], false))
            .Add(source.Pages[1].Id, new(source.Pages[1].Id, [restNote], false));
        source = source with { Annotations = marks };
        var chooser = new DocumentSavePageSelectionViewModel(source, third.Id, [third.Id, first.Id]);
        chooser.SetMultipleText("3,1,1"); var selection = chooser.Capture(EditingOutputFormat.Tiff);
        Assert.Equal(new[] { first.Id, third.Id }, selection.EditingPages);
        var split = DocumentSaveGraphPolicy.CaptureSplit(source, selection);
        Assert.Equal(new[] { first.Id, third.Id }, split.Selected.Pages.Select(page => page.Id));
        Assert.Equal(source.Pages[1].Id, Assert.Single(split.Remainder!.Pages).Id);
        Assert.DoesNotContain(excluded, split.Remainder.Pages); Assert.DoesNotContain(excluded, split.Selected.Pages);
        Assert.Equal(first.Transform, split.Selected.Pages[0].Transform); Assert.Equal(third.Crop, split.Selected.Pages[1].Crop);
        Assert.Equal(2, split.Selected.Annotations!.Count); Assert.Same(note, Assert.Single(split.Selected.Annotations[first.Id].Marks));
        Assert.Same(restNote, Assert.Single(Assert.Single(split.Remainder.Annotations!).Value.Marks));
        Assert.Equal(EditingOutputFormat.Tiff, split.Selected.Format); Assert.Equal(source.Format, split.Remainder.Format);
        Assert.Equal(7, chooser.SourceRevision); Assert.Same(marks, source.Annotations);
    }

    [Fact]
    public async Task DuplicateSubsetSubmitJoinsOneRequestAndDoesNotOverlapReopenOrRemainder()
    {
        var ports = new Desktop { HoldSubset = true }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); var first = root.SavePartCommand.ExecuteAsync();
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); var duplicate = root.SavePartCommand.ExecuteAsync();
        Assert.False(root.SaveLocalCommand.CanExecute(null)); Assert.False(root.ReopenCommand.CanExecute(null));
        Assert.False(root.RemainderCommand.CanExecute(null)); ports.Release.TrySetResult(); await Task.WhenAll(first, duplicate);
        Assert.Equal(1, ports.Submits); Assert.Same(ports.Observation, root.LastSaveResult);
        Assert.True(root.RemainderCommand.CanExecute(null));
    }

    [Fact]
    public async Task LateConfirmedFirstReceiptSurvivesCancellationAndCleanupFailureWithoutReplay()
    {
        var ports = new Desktop { HoldSubset = true, PublishOnCancel = true, FailAfterObservation = true };
        var root = Root(ports); await root.InitializeCommand.ExecuteAsync(); var save = root.SavePartCommand.ExecuteAsync();
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); Assert.True(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(3)));
        await save; Assert.Same(ports.Observation, root.LastSaveResult); Assert.True(root.LastSaveResult!.IsComplete);
        Assert.True(ports.Drained); Assert.Equal(1, ports.Submits); Assert.Equal(1, ports.Disposals);
    }

    [Fact]
    public async Task UnknownFirstObservationCannotOpenAssumedSavedSourceOrRemainderAndReopenNeverResubmits()
    {
        var ports = new Desktop { Unknown = true }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        Assert.False(root.OpenSavedCommand.CanExecute(null)); Assert.False(root.RemainderCommand.CanExecute(null));
        var original = root.LastSaveResult; await root.ReopenCommand.ExecuteAsync(); await root.RecoverCommand.ExecuteAsync();
        Assert.Same(original, root.LastSaveResult); Assert.Equal(1, ports.Submits); Assert.Equal(1, ports.Reopens);
        Assert.Equal(1, ports.Recoveries); Assert.False(root.RemainderCommand.CanExecute(null));
    }

    [Fact]
    public async Task RootCloseJoinsActiveRemainderAndRefusedCleanupCanBeRetried()
    {
        var ports = new Desktop { HoldRemainder = true, FailDisposeOnce = true }; var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        var handle = root.LastSaveResult; var remainder = root.RemainderCommand.ExecuteAsync();
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3)); Assert.False(await root.PrepareCloseAsync()); await remainder;
        Assert.True(ports.Drained); Assert.Same(handle, root.LastSaveResult); Assert.True(root.RemainderCommand.CanExecute(null));
        Assert.True(await root.PrepareCloseAsync()); Assert.Equal(1, ports.Submits); Assert.Equal(2, ports.Disposals);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnresolvedSubsetCannotBeDisplacedByDistinctLocalOrFaxSave(bool partial, bool fax)
    {
        var ports = new Desktop { Unknown = !partial };
        if (partial) ports.Observation = ports.Observation with { Phase = DocumentSavePhase.ContentConfirmed, Completed = 0 };
        await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        var first = root.LastSaveResult!;
        Assert.NotEqual(first.OperationId, ports.NextSave.OperationId);
        var next = fax ? root.SaveFaxCommand : root.SaveLocalCommand;
        await next.ExecuteAsync(); await next.ExecuteAsync();
        await root.ReopenCommand.ExecuteAsync(); await root.RecoverCommand.ExecuteAsync();
        Assert.Equal(first.OperationId, ports.RecoveredOperation);
        Assert.Same(first, root.LastSaveResult);
        Assert.Equal(0, ports.LocalSaves + ports.FaxSaves);
        Assert.Equal(1, ports.Submits);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OrdinaryUnknownLocalOrFaxSaveKeepsItsRecoveryUntilExactCompletion(bool fax)
    {
        var ports = new Desktop(); ports.NextSave = ports.NextSave with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.DispatchIntent, Identities = null, Completed = 0 };
        await using var root = Root(ports); await root.InitializeCommand.ExecuteAsync();
        var command = fax ? root.SaveFaxCommand : root.SaveLocalCommand;
        await command.ExecuteAsync(); var first = root.LastSaveResult!;
        ports.NextSave = ports.Observation;
        await root.SaveLocalCommand.ExecuteAsync(); await root.SaveFaxCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        Assert.Contains("Новое сохранение недоступно", root.Status);
        Assert.Equal(1, ports.LocalSaves + ports.FaxSaves); Assert.Equal(0, ports.Submits);
        ports.CancelRecovery = true; await root.RecoverCommand.ExecuteAsync();
        await root.ReopenCommand.ExecuteAsync(); await command.ExecuteAsync(); Assert.Same(first, root.LastSaveResult);
        ports.CancelRecovery = false;
        ports.RecoveryResult = first with
        {
            Outcome = DocumentSaveOutcome.Committed,
            Phase = DocumentSavePhase.Completed,
            Identities = new(31, 32),
            Completed = first.Required
        };
        await root.RecoverCommand.ExecuteAsync(); Assert.True(root.LastSaveResult!.IsComplete);
        ports.CancelWrite = true; await command.ExecuteAsync(); Assert.Equal(first.OperationId, root.LastSaveResult.OperationId);
        Assert.Contains("Предыдущая попытка", root.Status);
        ports.CancelWrite = false; await command.ExecuteAsync(); Assert.Same(ports.NextSave, root.LastSaveResult);
        Assert.Equal(3, ports.LocalSaves + ports.FaxSaves); Assert.Equal(first.OperationId, ports.RecoveredOperation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FirstCompletionAndCancelledOrFailedRemainderDoNotReleaseHoldUntilExplicitDisposition(bool fax)
    {
        var ports = new Desktop { Unknown = true }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync(); var first = root.LastSaveResult!;
        ports.RecoveryResult = first with { Outcome = DocumentSaveOutcome.Committed, Phase = DocumentSavePhase.Completed, Completed = first.Required };
        await root.RecoverCommand.ExecuteAsync(); Assert.True(root.RemainderCommand.CanExecute(null));
        var next = fax ? root.SaveFaxCommand : root.SaveLocalCommand;
        await root.RemainderCommand.ExecuteAsync(); await next.ExecuteAsync(); Assert.Same(ports.RecoveryResult, root.LastSaveResult);
        ports.FailRemainderOnce = true; await root.RemainderCommand.ExecuteAsync();
        await root.ReopenCommand.ExecuteAsync(); await next.ExecuteAsync(); Assert.Equal(0, ports.LocalSaves + ports.FaxSaves);
        ports.ResolveRemainder = true; await root.RemainderCommand.ExecuteAsync();
        await next.ExecuteAsync(); Assert.Same(ports.NextSave, root.LastSaveResult); Assert.Equal(1, ports.LocalSaves + ports.FaxSaves);
        Assert.Equal(1, ports.Submits); Assert.Equal(first.OperationId, ports.RecoveredOperation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateOrdinaryReceiptAndFailedCloseRetainExactHandleAfterCancelledWrite(bool fax)
    {
        var ports = new Desktop { HoldWrite = true, PublishOnCancel = true, FailAfterObservation = true, FailDisposeOnce = true };
        ports.NextSave = ports.NextSave with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.ServerReturned, Completed = 0 };
        var root = Root(ports); await root.InitializeCommand.ExecuteAsync();
        var command = fax ? root.SaveFaxCommand : root.SaveLocalCommand; var write = command.ExecuteAsync();
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.False(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(3))); await write;
        Assert.Same(ports.NextSave, root.LastSaveResult);
        await root.SaveLocalCommand.ExecuteAsync(); await root.SaveFaxCommand.ExecuteAsync();
        Assert.Equal(1, ports.LocalSaves + ports.FaxSaves);
        await root.RecoverCommand.ExecuteAsync(); Assert.Equal(ports.NextSave.OperationId, ports.RecoveredOperation);
        Assert.True(await root.PrepareCloseAsync()); await root.DisposeAsync();
    }

    [Fact]
    public async Task RecoveryReceiptSurvivesFailedWindowCleanupAndKeepsSameSubsetUntilDisposition()
    {
        var ports = new Desktop { Unknown = true }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        var first = root.LastSaveResult!;
        ports.RecoveryResult = first with { Outcome = DocumentSaveOutcome.Committed, Phase = DocumentSavePhase.Completed, Completed = first.Required };
        ports.FailRecoveryCleanup = true; await root.RecoverCommand.ExecuteAsync();
        Assert.Same(ports.RecoveryResult, root.LastSaveResult); Assert.True(root.RemainderCommand.CanExecute(null));
        await root.SaveLocalCommand.ExecuteAsync(); Assert.Equal(0, ports.LocalSaves);
        ports.ResolveRemainder = true; await root.RemainderCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.Same(ports.NextSave, root.LastSaveResult); Assert.Equal(1, ports.Submits);
    }

    [Theory]
    [InlineData(DocumentSavePhase.Accepted)]
    [InlineData(DocumentSavePhase.Aborted)]
    public async Task ProvenNoEffectOrdinaryReceiptPermitsFreshWriteButAbortedSubsetRequiresDisposition(DocumentSavePhase phase)
    {
        var ports = new Desktop(); ports.NextSave = ports.NextSave with { Outcome = DocumentSaveOutcome.NotStarted, Phase = phase, Identities = null, Completed = 0 };
        await using var root = Root(ports); await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        ports.NextSave = ports.Observation; await root.SaveLocalCommand.ExecuteAsync(); Assert.Equal(2, ports.LocalSaves);
        ports.Observation = ports.Observation with { OperationId = Guid.NewGuid(), Outcome = DocumentSaveOutcome.NotStarted, Phase = DocumentSavePhase.Aborted, Identities = null, Completed = 0 };
        await root.SavePartCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync(); Assert.Equal(2, ports.LocalSaves);
        ports.ResolveRemainder = true; await root.RemainderCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.Equal(3, ports.LocalSaves);
    }

    [Fact]
    public async Task CopyRendersOnlyRequestedPagesAndSurvivesOriginalAndRemainderDisposal()
    {
        await using var fixture = await PreparedSubset.OpenAsync();
        var copy = await fixture.Remainders.OpenIndependentCopyAsync(fixture.Operation, default);
        await using var view = new DocumentDetachedCopyViewModel(copy, NullLogger<DocumentDetachedCopyViewModel>.Instance);
        Assert.Equal(0, fixture.CopyPorts.Renders); Assert.False(view.IsReady);
        Assert.Throws<InvalidOperationException>(view.AcceptOwnership);
        await view.LoadCommand.ExecuteAsync(); Assert.True(view.IsReady); view.AcceptOwnership();
        Assert.Equal(1, fixture.CopyPorts.Renders);
        await fixture.Registry.DisposeAsync(); await fixture.Remainders.DiscardAsync(fixture.Operation, default); fixture.Released = true;
        Assert.Equal(1, fixture.Remainders.PendingCount); Assert.NotNull(view.Frame);
        await view.SelectCommand.ExecuteAsync(1); Assert.Equal(2, fixture.CopyPorts.Renders); Assert.Equal(1, view.PageNumber);
        await view.DisposeAsync(); Assert.Equal(0, fixture.Remainders.PendingCount); Assert.Equal(1, fixture.CopyPorts.Lease!.Disposals);
    }

    [Fact]
    public async Task FailedCopyHandoffDrainsRendererButCallerStillOwnsLease()
    {
        await using var fixture = await PreparedSubset.OpenAsync();
        var copy = await fixture.Remainders.OpenIndependentCopyAsync(fixture.Operation, default);
        fixture.CopyPorts.HoldRender = true;
        var view = new DocumentDetachedCopyViewModel(copy, NullLogger<DocumentDetachedCopyViewModel>.Instance);
        var loading = view.LoadCommand.ExecuteAsync(); await fixture.CopyPorts.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await view.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); await loading;
        Assert.True(fixture.CopyPorts.Drained); Assert.Equal(0, fixture.CopyPorts.Lease!.Disposals); Assert.Null(view.Frame);
        await copy.DisposeAsync(); Assert.Equal(1, fixture.CopyPorts.Lease.Disposals);
    }

    [Fact]
    public async Task FailedTransferredCopyLeaseDisposalRetainsOwnerUntilExplicitRetry()
    {
        await using var fixture = await PreparedSubset.OpenAsync();
        var copy = await fixture.Remainders.OpenIndependentCopyAsync(fixture.Operation, default);
        var view = new DocumentDetachedCopyViewModel(copy, NullLogger<DocumentDetachedCopyViewModel>.Instance);
        await view.LoadCommand.ExecuteAsync(); view.AcceptOwnership(); fixture.CopyPorts.Lease!.FailOnce = true;
        await Assert.ThrowsAsync<IOException>(() => view.DisposeAsync().AsTask());
        Assert.Equal(2, fixture.Remainders.PendingCount); Assert.Equal(1, fixture.CopyPorts.Lease.Disposals);
        await view.DisposeAsync(); Assert.Equal(1, fixture.Remainders.PendingCount); Assert.Equal(2, fixture.CopyPorts.Lease.Disposals);
    }

    [Fact]
    public async Task ProvenAbortedFirstOffersOnlyExplicitPrivateDiscardAndChecksJournalAtExecution()
    {
        await using var fixture = await PreparedSubset.OpenAsync();
        fixture.Journal.Entry = fixture.Journal.Entry! with { Phase = DocumentSavePhase.Aborted, Identities = null, Completed = 0 };
        var aborted = new DocumentSaveResult(fixture.Operation, DocumentSaveOutcome.NotStarted, DocumentSavePhase.Aborted,
            null, DocumentSaveRequiredSteps.PropertiesAndPersons, 0, DocumentSaveIssue.Cancelled, []);
        await using var decision = new DocumentSaveRemainderViewModel(fixture.Operation, fixture.Remainders,
            NullLogger<DocumentSaveRemainderViewModel>.Instance, firstObservation: aborted);
        await decision.LoadCommand.ExecuteAsync(); Assert.False(decision.CanSave); Assert.False(decision.CanOpenCopy);
        Assert.Null(decision.Remainder); Assert.Equal(DocumentSaveRemainderChoice.DontSave, decision.Choice);
        fixture.Journal.Entry = fixture.Journal.Entry with { Phase = DocumentSavePhase.DispatchIntent };
        await decision.ApplyCommand.ExecuteAsync(); Assert.False(decision.Resolved); Assert.Equal(1, fixture.Remainders.PendingCount);
        fixture.Journal.Entry = fixture.Journal.Entry with { Phase = DocumentSavePhase.Aborted };
        await decision.ApplyCommand.ExecuteAsync(); Assert.True(decision.Resolved); Assert.Equal(0, fixture.Remainders.PendingCount); fixture.Released = true;
    }

    private static DocumentEditingSnapshot Snapshot()
    {
        var artifact = Guid.NewGuid(); var geometry = new EditingPageGeometry(600, 800, 72, 72, EditingCoordinateSpace.PdfPoints);
        var pages = Enumerable.Range(0, 4).Select(index => new EditingPage(Guid.NewGuid(), artifact, index, geometry,
            new(index % 4), geometry.Bounds, index != 3)).ToImmutableArray();
        return new(7, pages, EditingOutputFormat.Pdf, true, true, false, false);
    }
    private static DocumentSaveStandViewModel Root(Desktop ports) => new(ports, NullLogger<DocumentSaveStandViewModel>.Instance);
    private sealed class Desktop : IDocumentSaveStandInteraction
    {
        public bool HoldSubset, PublishOnCancel, FailAfterObservation, Unknown, HoldRemainder, FailDisposeOnce, Drained;
        public bool HoldWrite, CancelWrite, CancelRecovery, ResolveRemainder, RemainderResolved, FailRemainderOnce, FailRecoveryCleanup;
        public DocumentSaveResult? RecoveryResult;
        public int Submits, Disposals, Reopens, Recoveries, LocalSaves, FaxSaves;
        public Guid RecoveredOperation;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DocumentSaveResult Observation = new(Guid.NewGuid(), DocumentSaveOutcome.Committed, DocumentSavePhase.Completed,
            new(11, 12), DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveIssue.None, [])
        { Backend = DocumentSaveBackend.SimulatorArchive };
        public DocumentSaveResult NextSave = new(Guid.NewGuid(), DocumentSaveOutcome.Committed, DocumentSavePhase.Completed,
            new(21, 22), DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveIssue.None, [])
        { Backend = DocumentSaveBackend.SimulatorArchive };
        public bool CanSaveFax => true; public bool IsAvailable => true; public bool CanSavePart => true;
        public bool CanOpenRemainder => (SubsetResult?.IsComplete == true || SubsetResult?.Phase == DocumentSavePhase.Aborted) && !RemainderResolved;
        public bool HasPendingRemainder => SubsetResult is not null && !RemainderResolved;
        public DocumentSaveResult? SubsetResult { get; private set; }
        public DocumentSaveResult? SaveObservation { get; private set; }
        public event EventHandler? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) { LocalSaves++; return WriteAsync(token); }
        public Task<bool> OpenFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) { FaxSaves++; return WriteAsync(token); }
        private async Task<DocumentSaveResult?> WriteAsync(CancellationToken token)
        {
            if (CancelWrite) return null;
            try { if (HoldWrite) { Entered.TrySetResult(); await Release.Task.WaitAsync(token); } }
            catch (OperationCanceledException) when (PublishOnCancel) { }
            SaveObservation = NextSave; if (FailAfterObservation) throw new IOException(); return NextSave;
        }
        public async Task<DocumentSaveResult?> SavePartAsync(CancellationToken token)
        {
            Submits++;
            try { if (HoldSubset) { Entered.TrySetResult(); await Release.Task.WaitAsync(token); } }
            catch (OperationCanceledException) when (PublishOnCancel) { }
            finally { Drained = true; }
            if (Unknown) Observation = Observation with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.ServerReturned, Completed = 0 };
            SaveObservation = SubsetResult = Observation; if (FailAfterObservation) throw new IOException(); return Observation;
        }
        public async Task OpenRemainderAsync(CancellationToken token)
        {
            Entered.TrySetResult();
            try
            {
                if (HoldRemainder) await Release.Task.WaitAsync(token);
                if (FailRemainderOnce) { FailRemainderOnce = false; throw new IOException(); }
                if (ResolveRemainder) RemainderResolved = true;
            }
            finally { Drained = true; }
        }
        public Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
        {
            Recoveries++; RecoveredOperation = original.OperationId;
            if (CancelRecovery) return Task.FromResult<DocumentSaveResult?>(null);
            var observed = RecoveryResult ?? original; SaveObservation = observed;
            if (SubsetResult?.OperationId == original.OperationId) SubsetResult = observed;
            if (FailRecoveryCleanup) throw new IOException(); return Task.FromResult<DocumentSaveResult?>(observed);
        }
        public Task<bool> ReopenAsync(CancellationToken token) { Reopens++; return Task.FromResult(true); }
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) => Task.FromResult(new EditingHostDecision(true));
        public ValueTask DisposeAsync() { Disposals++; if (FailDisposeOnce) { FailDisposeOnce = false; throw new IOException(); } return ValueTask.CompletedTask; }
    }

    /// <summary>Uses public preparation/registry APIs to create a real independent Application owner without reflection or fake ownership tokens.</summary>
    private sealed class PreparedSubset : IAsyncDisposable
    {
        internal readonly EditingFixture Data = new();
        internal readonly Journal Journal = new(); internal readonly CopyPorts CopyPorts = new();
        internal readonly DocumentEditingOwnerRegistry Registry;
        internal readonly DocumentSaveRemainders Remainders;
        internal readonly DocumentSavePreparation Preparation;
        internal readonly DocumentReadContext Origin;
        internal Guid Operation; internal bool Released, PreparationReleased;
        private PreparedSubset(bool stand, IDocumentSaveRemainderPersistence? persistence)
        {
            Origin = stand ? new SimulatorDocumentContext(Guid.NewGuid(), 1) : Data.Origin;
            Registry = new(Data.Factory, NullLogger<DocumentEditingOwnerRegistry>.Instance);
            Remainders = new(Journal, NullLogger<DocumentSaveRemainders>.Instance, CopyPorts, CopyPorts, persistence);
            Preparation = new(Data, Data, NullLogger<DocumentSavePreparation>.Instance, Registry, Remainders);
        }
        internal static async Task<PreparedSubset> OpenAsync(bool stand = false, bool releasePreparation = true, bool retainRemainder = true,
            IDocumentSaveRemainderPersistence? persistence = null, bool dirtySource = false)
        {
            var fixture = new PreparedSubset(stand, persistence);
            var opened = await fixture.Registry.GetOrOpenAsync(new(fixture.Origin, fixture.Data.Image), default);
            var owner = opened.Owner!; var graph = (await owner.ExecuteAsync(new ReadEditingState(), default)).State!.Graph;
            if (dirtySource) graph = (await owner.ExecuteAsync(new RotateEditingPages([graph.Pages[0].Id], 1), default)).State!.Graph;
            var access = new DocumentEditingAccessService(DocumentPropertyServiceTests.Service(fixture.Data.Properties), fixture.Data.Content,
                NullLogger<DocumentEditingAccessService>.Instance);
            var baseline = (await access.ReadAsync(fixture.Origin, fixture.Data.Image, default)).Access!;
            fixture.Operation = Guid.NewGuid();
            var input = new DocumentPropertyDraft(new(10, "", "", null, false, ""), false, true, [1]);
            var request = new DocumentSaveRequest(fixture.Operation, 1, stand ? fixture.Origin : null, null,
                new EditingDocumentSaveSource(owner.DraftId, graph.Revision, baseline),
                new(DocumentSaveMode.NewDocument, 1, null, null, null, true, null, input),
                new(EditingOutputFormat.Pdf, retainRemainder ? [graph.Pages[0].Id] : [], []) { RetainPageRemainder = retainRemainder }, [], null, []);
            var artifact = await fixture.Preparation.PrepareAsync(request, default);
            fixture.Journal.Entry = new(fixture.Operation, 1, 1, DocumentSaveMode.NewDocument, 1, null, null,
                DocumentSavePhase.Completed, artifact, Guid.NewGuid(), new(11, 12), request.Required, request.Required)
            { Backend = stand ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive, ExpectedImage = new(null, 0, true) };
            if (releasePreparation) { await fixture.Preparation.ReleaseAsync(fixture.Operation, default); fixture.PreparationReleased = true; }
            return fixture;
        }
        public async ValueTask DisposeAsync()
        {
            if (!PreparationReleased) { await Preparation.ReleaseAsync(Operation, default); PreparationReleased = true; }
            if (!Released) { if (Remainders.PendingCount != 0) await Remainders.DiscardAsync(Operation, default); Released = true; }
            await Registry.DisposeAsync(); await Remainders.DisposeAsync();
        }
    }
    private sealed class Journal : IDocumentSaveJournal
    {
        internal DocumentSaveJournalEntry? Entry;
        internal Func<Guid, DocumentSaveJournalEntry?>? ReadOverride;
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(ReadOverride is null ? Entry : ReadOverride(operationId));
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int limit, CancellationToken token) => throw new NotSupportedException();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) => throw new NotSupportedException();
    }
    private sealed class CopyPorts : IEditingArtifactOutputPreparer, IEditingArtifactRenderer
    {
        internal int Renders; internal bool HoldRender, Drained; internal CopyLease? Lease;
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IEditingArtifactLease> PrepareNativeOutputAsync(DocumentEditingSnapshot graph, ImmutableArray<IEditingArtifactLease> sources, CancellationToken token)
        {
            Lease = new() { NativePages = graph.Pages.Select(page => EditingOutputGeometryPolicy.For(page, graph.Format)).ToImmutableArray() };
            return Task.FromResult<IEditingArtifactLease>(Lease);
        }
        public async Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView view,
            int maxWidth, int maxHeight, CancellationToken token)
        {
            Renders++; Entered.TrySetResult();
            try { if (HoldRender) await Task.Delay(Timeout.InfiniteTimeSpan, token); token.ThrowIfCancellationRequested(); return new(source.NativePages.Length, 1, 1, [1, 2, 3, 255], 0); }
            finally { Drained = true; }
        }
    }
    private sealed class CopyLease : IEditingArtifactLease
    {
        public Guid Id { get; } = Guid.NewGuid(); public ImmutableArray<EditingPageGeometry> NativePages { get; init; }
        public EditingOutputFormat PreferredOutput => EditingOutputFormat.Pdf; public long Bytes => 1000; public string Sha256 => new('A', 64);
        internal int Disposals; internal bool FailOnce;
        public ValueTask DisposeAsync() { Disposals++; if (FailOnce) { FailOnce = false; throw new IOException(); } return ValueTask.CompletedTask; }
    }
}
