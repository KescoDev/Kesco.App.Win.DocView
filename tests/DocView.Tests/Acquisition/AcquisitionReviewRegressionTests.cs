using System.Collections.Immutable;
using System.Reflection;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;

namespace DocView.Tests.Acquisition;

public sealed partial class AcquisitionReviewRegressionTests
{
    [Fact]
    public async Task UnknownImportSurvivesRepeatRefreshPreviewReselectionAndRecoversOnlyOriginalCapture()
    {
        var source = new Source(); var save = new Save { LoseReply = true };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        var target = new AcquisitionTarget(11, 22, Guid.NewGuid(), false);
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.AddToCurrent, target, new SyntheticFeaturePreview());
        model.Selected = [source.First]; await model.ImportAsync(); var capture = model.CapturedImport;
        Assert.Equal(DeliveryState.Unknown, model.ImportReceipt!.State); Assert.Equal(1, save.Effects); Assert.Equal(0, source.Held);
        await model.ImportAsync(); model.BeginNewImport(); await model.RefreshAsync(); model.Selected = [source.Second];
        await model.PreviewAsync(); await model.ImportAsync(); model.BeginNewImport();
        Assert.Same(capture, model.CapturedImport); Assert.Equal(target, capture!.Target); Assert.Equal(source.First, Assert.Single(capture.Files));
        Assert.False(model.CanImport); Assert.False(model.CanBeginNewImport); Assert.Equal(1, save.Calls); Assert.Equal(0, source.Held);
        await model.ReconcileImportAsync(); Assert.Same(capture, save.Queried);
        Assert.Equal(DeliveryState.Accepted, model.ImportReceipt.State); await model.ImportAsync(); Assert.Equal(1, save.Calls);
        Assert.True(model.CanBeginNewImport); Assert.Equal(1, save.Effects); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task AcceptedRepeatRequiresExplicitNewActionAndKeepsOriginalSources()
    {
        var source = new Source(); var save = new Save(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First]; await model.ImportAsync(); var first = model.CapturedImport!.IntentId;
        await model.RefreshAsync(); model.Selected = [source.First]; await model.ImportAsync(); Assert.Equal(1, save.Effects);
        model.BeginNewImport(); await model.ImportAsync(); Assert.Equal(2, save.Effects); Assert.NotEqual(first, model.CapturedImport!.IntentId);
        Assert.Equal(0, source.Held); Assert.Equal(2, source.Releases);
    }

    [Fact]
    public async Task ProvenNotStartedAllowsExplicitCorrectedImportAfterAllPartialHoldsAreReleased()
    {
        var source = new Source { FailSecond = true }; var save = new Save(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First, source.Second]; await model.ImportAsync();
        Assert.Equal(DeliveryState.NotStarted, model.ImportReceipt!.State); Assert.Equal(0, source.Held); Assert.Equal(0, save.Calls);
        await model.ImportAsync(); Assert.Equal(0, save.Calls); Assert.True(model.CanBeginNewImport);
        source.FailSecond = false; model.BeginNewImport(); await model.ImportAsync(); Assert.Equal(1, save.Effects); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task AcceptedRecoveryCannotHideRetainedCleanupAndCannotAdmitAnotherSave()
    {
        var source = new Source { FailRelease = true }; var save = new Save { LoseReply = true };
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First]; await model.ImportAsync();
        Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt!.Issue); Assert.Equal(1, source.Held);
        await model.ReconcileImportAsync(); Assert.Equal(DeliveryState.Accepted, model.ImportReceipt.State);
        Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt.Issue); model.BeginNewImport(); await model.ImportAsync();
        Assert.Equal(1, save.Calls); Assert.False(model.CanBeginNewImport); Assert.False(await delivery.RetryCleanupAsync());
        source.FailRelease = false; Assert.True(await delivery.RetryCleanupAsync()); Assert.Equal(0, source.Held);
        // The VM remains conservative after an Accepted cleanup failure; a new window requires the same drained owner.
        Assert.False(model.CanBeginNewImport); Assert.Equal(1, source.Releases);
    }

    [Fact]
    public async Task NotStartedWithFailedPartialCleanupDoesNotPermitNewIntent()
    {
        var source = new Source { FailSecond = true, FailRelease = true }; var save = new Save();
        await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First, source.Second]; await model.ImportAsync();
        Assert.Equal(DeliveryState.NotStarted, model.ImportReceipt!.State); Assert.Equal(DeliveryIssue.CleanupFailed, model.ImportReceipt.Issue);
        model.BeginNewImport(); await model.ImportAsync(); Assert.False(model.CanImport); Assert.Equal(0, save.Calls);
        source.FailRelease = false; Assert.True(await delivery.RetryCleanupAsync()); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task DefaultProducerRecoveryPreservesUnknownWithoutAnotherImport()
    {
        var source = new Source(); var save = new NoRecoverySave(); await using var delivery = new DeliveryCoordinator(new SimulatedDeliveryAttemptStore());
        await using var model = new AcquisitionViewModel(source, new(source, save, delivery), 7, AcquisitionMode.NewDocument, null);
        model.Selected = [source.First]; await model.ImportAsync(); await model.ReconcileImportAsync();
        Assert.Equal(DeliveryState.Unknown, model.ImportReceipt!.State); Assert.Equal(1, save.Calls); Assert.False(model.CanBeginNewImport); Assert.Equal(0, source.Held);
    }

    [Fact]
    public async Task OverflowDuringPausedDrainDeliversRescanWithoutAnyLaterProducerEventAndWaitsWhenEmpty()
    {
        var root = Path.Combine(Path.GetTempPath(), "docview-r3-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            await using var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            var publish = typeof(DirectoryIncomingFileSource).GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic)!
                .CreateDelegate<Action<IncomingFileChange>>(source);
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var reader = source.ChangesAsync(cancellation.Token).GetAsyncEnumerator();
            publish(new(IncomingChangeKind.Changed, "first.tif")); Assert.True(await reader.MoveNextAsync());
            Assert.Equal("first.tif", reader.Current.RelativeName);
            // The iterator is a controlled barrier: paused after its first yield, before the next drain read.
            await Task.Run(() => { for (int index = 0; index < 257; index++) publish(new(IncomingChangeKind.Changed, "next.tif")); });
            bool rescan = false;
            for (int index = 0; index < 257; index++)
            {
                Assert.True(await reader.MoveNextAsync());
                rescan |= reader.Current.Kind == IncomingChangeKind.RescanRequired;
            }
            Assert.True(rescan);
            var waiting = reader.MoveNextAsync().AsTask(); Assert.False(waiting.IsCompleted);
            cancellation.Cancel(); await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task DisposingEmptyWatcherCompletesPendingReaderWithoutPolling()
    {
        var root = Path.Combine(Path.GetTempPath(), "docview-r3-close-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root);
        try
        {
            await using var source = new DirectoryIncomingFileSource(root, IncomingFolderKind.Scanner, Guid.NewGuid());
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await using var reader = source.ChangesAsync(deadline.Token).GetAsyncEnumerator();
            var waiting = reader.MoveNextAsync().AsTask(); Assert.False(waiting.IsCompleted);
            await source.DisposeAsync(); Assert.False(await waiting);
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private sealed class Source : IIncomingFileSource
    {
        internal readonly IncomingFile First = File("one.tif"), Second = File("two.tif");
        internal int Held, Releases; internal bool FailSecond, FailRelease;
        private static IncomingFile File(string name) => new(Guid.NewGuid(), name, 1, DateTime.UnixEpoch, DateTime.UnixEpoch, DateTime.UnixEpoch, "Synthetic", Guid.NewGuid().ToString("N"));
        public ValueTask<IncomingFilePage> ListAsync(string? cursor, CancellationToken token) => ValueTask.FromResult(new IncomingFilePage([First, Second], null));
        public ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); if (FailSecond && file == Second) throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
            Held++; return ValueTask.FromResult<IIncomingFileRead>(new Read(file, this));
        }
        public async IAsyncEnumerable<IncomingFileChange> ChangesAsync([System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token) { await Task.CompletedTask; yield break; }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        private sealed class Read(IncomingFile file, Source source) : IIncomingFileRead
        {
            public IncomingFile File => file; public Stream Content { get; } = new MemoryStream(new byte[] { 1 }, writable: false);
            public async ValueTask DisposeAsync()
            {
                if (source.FailRelease) throw new IOException("Synthetic cleanup refusal.");
                await Content.DisposeAsync(); source.Held--; source.Releases++;
            }
        }
    }
    private sealed class Save : IAcquisitionSaveConsumer
    {
        internal int Calls, Effects; internal bool LoseReply; internal AcquisitionRequest? Queried;
        public async ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        {
            Calls++; foreach (var source in sources) Assert.Equal(1, await source.Content.ReadAsync(new byte[1], token));
            Effects++; if (LoseReply) throw new IOException("Synthetic response loss.");
            return new(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-IMPORT");
        }
        public ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
        { Queried = request; return ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Accepted, DeliveryIssue.None, "SIM-IMPORT")); }
    }
    private sealed class NoRecoverySave : IAcquisitionSaveConsumer
    {
        internal int Calls;
        public ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token)
        { Calls++; throw new IOException("Synthetic response loss."); }
    }
}
