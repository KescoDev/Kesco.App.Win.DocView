using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Portable rendition admission, exact-result ownership and root close regressions; no WPF or real SQL.</summary>
public sealed class DocumentRenditionDesktopTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task PendingOrdinaryOrSubsetPreventsBothNewRenditionCommands(bool subset, bool printed)
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var target = root.ExistingTargetResult;
        ports.Next = Unknown();
        if (subset) await root.SavePartCommand.ExecuteAsync(); else await root.SaveLocalCommand.ExecuteAsync();
        var pending = root.LastSaveResult;
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        Assert.Equal(0, ports.Renditions); Assert.Same(pending, root.LastSaveResult); Assert.Same(target, root.ExistingTargetResult);
        Assert.Contains("Новое сохранение недоступно", root.Status);
        ports.Recovered = Complete(pending!.OperationId);
        await root.RecoverCommand.ExecuteAsync();
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        Assert.Equal(subset ? 0 : 1, ports.Renditions);
        if (subset) { await root.RemainderCommand.ExecuteAsync(); await root.SavePrintedFormCommand.ExecuteAsync(); Assert.Equal(1, ports.Renditions); }
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task UnknownRenditionIncludingFailedCleanupHoldsAllWritesUntilExactRecovery(bool printed, bool failCleanup)
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        ports.Next = Unknown(); ports.FailAfterObservation = failCleanup;
        await (printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand).ExecuteAsync();
        var pending = root.LastSaveResult; Assert.Same(ports.Next, pending);
        await root.SaveLocalCommand.ExecuteAsync(); await root.SaveFaxCommand.ExecuteAsync(); await root.SavePartCommand.ExecuteAsync();
        await root.SaveRenditionCommand.ExecuteAsync(); await root.SavePrintedFormCommand.ExecuteAsync();
        Assert.Equal(1, ports.LocalSaves); Assert.Equal(0, ports.FaxSaves); Assert.Equal(0, ports.Subsets); Assert.Equal(1, ports.Renditions);
        await root.ReopenCommand.ExecuteAsync(); Assert.Same(pending, root.LastSaveResult);
        ports.FailAfterObservation = false; ports.Recovered = Complete(pending!.OperationId);
        await root.RecoverCommand.ExecuteAsync(); Assert.Equal(pending.OperationId, ports.RecoveredId);
        ports.Next = Complete(); await root.SaveLocalCommand.ExecuteAsync(); Assert.Equal(2, ports.LocalSaves);
    }

    [Fact]
    public async Task CancelledSourceReviewPreservesTheCompleteSelectedTarget()
    {
        var ports = new Desktop(); await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var target = root.ExistingTargetResult;
        ports.CancelRendition = true; await root.SaveRenditionCommand.ExecuteAsync();
        Assert.Same(target, root.LastSaveResult); Assert.Same(target, root.ExistingTargetResult);
        ports.CancelRendition = false; await root.SavePrintedFormCommand.ExecuteAsync(); Assert.Same(target, ports.CapturedTarget);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RootCloseJoinsSingleRenditionSubmissionAndRetainsLatePublication(bool printed)
    {
        var ports = new Desktop(); var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        ports.Next = Unknown(); ports.HoldRendition = true;
        var command = printed ? root.SavePrintedFormCommand : root.SaveRenditionCommand;
        var running = command.ExecuteAsync(); await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Same(running, command.ExecuteAsync());
        Assert.True(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(3))); await running;
        Assert.Equal(1, ports.Renditions); Assert.True(ports.Drained); Assert.True(ports.Disposed); Assert.Same(ports.Next, root.LastSaveResult);
    }

    [Fact]
    public async Task PositiveIdsOfAnUnconfirmedFirstSaveDoNotAuthorizeTargetSelection()
    {
        var ports = new Desktop { Next = Unknown() }; await using var root = Root(ports);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.Null(root.ExistingTargetResult); Assert.False(root.SaveRenditionCommand.CanExecute(null));
        Assert.False(root.SavePrintedFormCommand.CanExecute(null));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RenditionExplicitReviewCancellationAndStaleRecheckHaveNoPreparationOrDispatch(bool stale)
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var request = Request(selection);
        var interaction = new Review { Accept = stale, OnReview = () => ports.Denied = stale };
        await using var model = Model(request, ports, saves, interaction, selection);
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(1, interaction.Reviews); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches); Assert.Null(model.Result);
        Assert.False(selection.Disposed); Assert.True(model.CanSubmit);
    }

    [Fact]
    public async Task MainChoiceFreezesDuringReviewAndDuplicateSubmitCannotChangeTarget()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var request = Request(selection); var interaction = new Review { Hold = true };
        await using var model = Model(request, ports, saves, interaction, selection);
        model.MakeMain = true; Assert.Equal(request.DestinationBaseline, model.Captured.DestinationBaseline);
        var running = model.SaveCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Throws<InvalidOperationException>(() => model.MakeMain = false);
        Assert.Same(running, model.SaveCommand.ExecuteAsync()); interaction.Release.TrySetResult(); await running;
        Assert.Equal(1, ports.Dispatches); Assert.Equal(request.Intent.DocumentId, ports.Dispatched!.Intent.DocumentId);
        Assert.True(ports.Dispatched.Intent.MakeMain); Assert.Equal(DocumentSaveDialogState.ReconciliationRequired, model.State);
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, ports.Dispatches);
    }

    [Fact]
    public async Task CloseCancelsAndJoinsOwnedReviewWithoutPublishingOrDroppingRegistration()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration(); var interaction = new Review { Hold = true };
        var model = Model(Request(selection), ports, saves, interaction, selection);
        var running = model.SaveCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); await running;
        Assert.True(interaction.Drained); Assert.True(selection.Disposed); Assert.Equal(0, ports.Preparations); Assert.Equal(0, ports.Dispatches);
    }

    [Fact]
    public async Task FailedRegistrationCleanupRetainsExactUnknownAndPermitsExplicitCloseRetry()
    {
        var ports = new SavePorts(); await using var saves = ports.Coordinator();
        var selection = new Registration { RemainingFailures = 2 }; var request = Request(selection);
        var model = Model(request, ports, saves, new Review(), selection);
        await model.SaveCommand.ExecuteAsync(); var actual = model.Result;
        Assert.NotNull(actual); Assert.Equal(request.OperationId, actual.OperationId); Assert.False(actual.IsComplete);
        await Assert.ThrowsAsync<IOException>(async () => await model.DisposeAsync());
        Assert.Same(actual, model.Result); await model.DisposeAsync(); Assert.True(selection.Disposed); Assert.Equal(1, ports.Dispatches);
    }

    private static DocumentSaveStandViewModel Root(Desktop ports) => new(ports, NullLogger<DocumentSaveStandViewModel>.Instance);
    private static DocumentSaveResult Complete(Guid? operation = null) => new(operation ?? Guid.NewGuid(), DocumentSaveOutcome.Committed,
        DocumentSavePhase.Completed, new(11, 12), DocumentSaveRequiredSteps.PropertiesAndPersons,
        DocumentSaveRequiredSteps.PropertiesAndPersons, DocumentSaveIssue.None, [])
    { Backend = DocumentSaveBackend.SimulatorArchive };
    private static DocumentSaveResult Unknown() => Complete() with { Outcome = DocumentSaveOutcome.OutcomeUnknown, Phase = DocumentSavePhase.ServerReturned, Completed = 0 };

    private sealed class Desktop : IDocumentSaveStandInteraction
    {
        public DocumentSaveResult Next = Complete(); public DocumentSaveResult? Recovered, CapturedTarget;
        public int LocalSaves, FaxSaves, Subsets, Renditions; public Guid RecoveredId;
        public bool CancelRendition, FailAfterObservation, HoldRendition, Drained, Disposed;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CanSaveFax => true; public bool CanSavePart => true; public bool CanOpenRemainder => HasPendingRemainder;
        public bool HasPendingRemainder { get; private set; }
        public bool IsAvailable => !Disposed;
        public DocumentSaveResult? SaveObservation { get; private set; }
        public event EventHandler? Changed { add { } remove { } }
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) { LocalSaves++; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) { FaxSaves++; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task<DocumentSaveResult?> SavePartAsync(CancellationToken token) { Subsets++; HasPendingRemainder = true; SaveObservation = Next; return Task.FromResult<DocumentSaveResult?>(Next); }
        public Task OpenRemainderAsync(CancellationToken token) { HasPendingRemainder = false; return Task.CompletedTask; }
        public Task<bool> OpenFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public async Task<DocumentSaveResult?> SaveRenditionAsync(DocumentSaveResult original, bool printedForm, CancellationToken token)
        {
            Assert.True(original.IsComplete); CapturedTarget = original; Renditions++;
            if (CancelRendition) return null;
            try { if (HoldRendition) { Entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); } }
            catch (OperationCanceledException) { }
            finally { Drained = true; }
            SaveObservation = Next; if (FailAfterObservation) throw new IOException(); return Next;
        }
        public Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
        { RecoveredId = original.OperationId; SaveObservation = Recovered ?? original; return Task.FromResult<DocumentSaveResult?>(SaveObservation); }
        public Task<bool> ReopenAsync(CancellationToken token) => Task.FromResult(true);
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) { Assert.False(HoldRendition && !Drained); return Task.FromResult(new EditingHostDecision(true)); }
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }

    private static DocumentSaveRequest Request(Registration selection)
    {
        var now = new DateTime(2026, 10, 6, 12, 0, 0, DateTimeKind.Utc);
        var target = new DocumentPropertySnapshot(11, 1, new(1, "", "", null, false, ""), null, 1, 1, now, now,
            [new(1, 1, 0, 1, now, false)], [], false, true, 0, DocumentPropertyFields.All);
        return new(Guid.NewGuid(), 1, new SimulatorDocumentContext(Guid.NewGuid(), 1), target,
            new LocalDocumentSaveSource(selection.Selection), new(DocumentSaveMode.NewImage, 1, 11, null, null, false, null,
                new(target.Values, false, true, [1])), new(EditingOutputFormat.Pdf, [], []), [], null, []);
    }
    private static DocumentRenditionSaveViewModel Model(DocumentSaveRequest request, SavePorts ports, DocumentSaveCoordinator saves, Review review, Registration selection) =>
        new(request, DocumentSaveBackend.SimulatorArchive, ports, saves, review, NullLogger<DocumentRenditionSaveViewModel>.Instance, selection);
    private sealed class Registration : IEditingImportRegistration
    {
        public EditingImportSelection Selection { get; } = new(Guid.NewGuid());
        public bool Disposed; public int RemainingFailures;
        public void Dispose() { if (RemainingFailures-- > 0) throw new IOException(); Disposed = true; }
    }
    private sealed class Review : IDocumentRenditionSaveInteraction
    {
        public bool Accept = true, Hold, Drained; public int Reviews; public Action? OnReview;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<DocumentSavePickedSource?> PickSourceAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<bool> ConfirmAsync(ImmutableArray<DocumentPropertyIssue> warnings, CancellationToken token) => Task.FromResult(true);
        public async Task<bool> ReviewRenditionAsync(DocumentSaveRequest captured, CancellationToken token)
        {
            Reviews++; Entered.TrySetResult();
            try { if (Hold) await Release.Task.WaitAsync(token); OnReview?.Invoke(); return Accept; }
            finally { Drained = true; }
        }
    }
    private sealed class SavePorts : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging,
        IDocumentSaveJournal, IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps
    {
        public bool Denied; public int Preparations, Dispatches; public DocumentSaveRequest? Dispatched;
        private DocumentSaveJournalEntry? entry;
        private readonly DocumentSaveArtifact artifact = new(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64));
        public DocumentSaveCoordinator Coordinator() => new(this, this, this, this, this, this, this, NullLogger<DocumentSaveCoordinator>.Instance);
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) =>
            Task.FromResult(new DocumentSaveAdmission(Denied ? DocumentSaveIssue.Conflict : DocumentSaveIssue.None, true, false, [], DocumentSaveBackend.SimulatorArchive));
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) { Preparations++; return Task.FromResult(artifact); }
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact value, CancellationToken token) => Task.FromResult(new DocumentSaveStage(Guid.NewGuid(), archiveId, value));
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) => Task.FromResult(entry);
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => throw new NotSupportedException();
        public Task WriteAsync(DocumentSaveJournalEntry value, long? expectedRevision, CancellationToken token)
        { Assert.Equal(expectedRevision, entry?.Revision); DocumentSaveJournalRules.ValidateTransition(entry, value); entry = value; return Task.CompletedTask; }
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
        { Dispatched = request; Dispatches++; throw new IOException(); }
        public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry value, CancellationToken token) => Task.FromResult<DocumentSaveProbe?>(null);
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) => throw new NotSupportedException();
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) => throw new NotSupportedException();
    }
}
