using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class DocumentSaveRecoveryDesktopTests
{
    [Fact]
    public async Task RootRetainsUnknownHandleAcrossCancelAndReopenAndNeverStartsAnotherSaveForRecovery()
    {
        var interaction = new StandInteraction();
        await using var root = Root(interaction);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var captured = root.LastSaveResult;
        Assert.Same(interaction.Observation, captured); Assert.Contains("не подтверждён", root.Status);
        interaction.CancelSave = true; await root.SaveLocalCommand.ExecuteAsync(); Assert.Same(captured, root.LastSaveResult);
        await root.ReopenCommand.ExecuteAsync(); Assert.Same(captured, root.LastSaveResult);
        await root.RecoverCommand.ExecuteAsync();
        Assert.Same(captured, interaction.Recovered); Assert.Equal(1, interaction.Saves); Assert.Equal(1, interaction.Reopens);
        Assert.Equal(1, interaction.Recoveries);
    }

    [Theory]
    [InlineData("operation")]
    [InlineData("backend")]
    [InlineData("identity")]
    public async Task RootRejectsForeignRecoveryWithoutReplacingOriginal(string mismatch)
    {
        var interaction = new StandInteraction(); await using var root = Root(interaction);
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        interaction.Returned = mismatch switch
        {
            "operation" => interaction.Observation with { OperationId = Guid.NewGuid() },
            "backend" => interaction.Observation with { Backend = DocumentSaveBackend.NativeArchive },
            _ => interaction.Observation with { Identities = new(999, 998) }
        };
        await root.RecoverCommand.ExecuteAsync(); Assert.Same(interaction.Observation, root.LastSaveResult);
        Assert.Contains("не завершено", root.Status);
    }

    [Fact]
    public async Task RootCloseCancelsAndJoinsActiveRecoveryThenFailedDisposalAllowsRetry()
    {
        var interaction = new StandInteraction { HoldRecovery = true, FailDisposeOnce = true };
        var root = Root(interaction); await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        var recovery = root.RecoverCommand.ExecuteAsync(); await interaction.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var duplicate = root.RecoverCommand.ExecuteAsync(); Assert.False(root.SaveLocalCommand.CanExecute(null));
        Assert.False(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(2)));
        await Task.WhenAll(recovery, duplicate); Assert.Equal(1, interaction.Recoveries); Assert.True(interaction.Drained);
        Assert.True(root.RecoverCommand.CanExecute(null)); Assert.Equal(1, interaction.Subscriptions);
        Assert.True(await root.PrepareCloseAsync()); Assert.Equal(0, interaction.Subscriptions);
        Assert.False(root.RecoverCommand.CanExecute(null)); await root.DisposeAsync();
    }

    [Fact]
    public async Task ReadonlyRecoveryThenCancelledFreshPromptCannotDispatchContentOrCompletion()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        var prompt = new Prompt(); await using var model = Model(ports, coordinator, prompt);
        Assert.Equal(0, ports.JournalReads);
        await model.RecoverCommand.ExecuteAsync(); Assert.NotNull(model.Review); Assert.True(model.ContinueCommand.CanExecute(null));
        Assert.Contains("осталось", Assert.Single(model.Groups));
        Assert.Equal(0, ports.Effects); Assert.Equal(0, ports.ForbiddenCalls);
        var previousReview = model.Review; await model.ContinueCommand.ExecuteAsync();
        Assert.NotSame(previousReview, prompt.Last); Assert.Equal(1, prompt.Calls); Assert.Equal(0, ports.Effects);
        Assert.Equal(0, ports.ForbiddenCalls); Assert.Contains("отменено", model.Status);
    }

    [Fact]
    public async Task FreshApprovedAttemptIsSingleFlightAndTerminalResultPreventsReplay()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        var prompt = new Prompt { Accept = true, Hold = true }; await using var model = Model(ports, coordinator, prompt);
        await model.RecoverCommand.ExecuteAsync(); var first = model.ContinueCommand.ExecuteAsync();
        await prompt.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); var duplicate = model.ContinueCommand.ExecuteAsync();
        Assert.False(model.RecoverCommand.CanExecute(null)); prompt.Release.TrySetResult(); await Task.WhenAll(first, duplicate);
        Assert.Equal(1, ports.Effects); Assert.Equal(1, prompt.Calls); Assert.True(model.Result!.IsComplete);
        Assert.NotEqual(model.OperationId, ports.Approval!.AttemptId); Assert.False(model.ContinueCommand.CanExecute(null));
        await model.ContinueCommand.ExecuteAsync(); await model.RecoverCommand.ExecuteAsync();
        Assert.Equal(1, ports.Effects); Assert.Equal(0, ports.ForbiddenCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StaleOrRevokedReviewCannotApplyGroupsAndRequiresNewReview(bool revoked)
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        var prompt = new Prompt { Accept = true, OnApprove = () => { if (revoked) ports.Revoked = true; else ports.Revision++; } };
        await using var model = Model(ports, coordinator, prompt); await model.RecoverCommand.ExecuteAsync();
        await model.ContinueCommand.ExecuteAsync(); Assert.Equal(0, ports.Effects); Assert.Null(model.Review);
        Assert.False(model.Result!.IsComplete); Assert.Equal(0, ports.ForbiddenCalls);
    }

    [Theory]
    [InlineData("operation")]
    [InlineData("backend")]
    [InlineData("identity")]
    [InlineData("missing")]
    [InlineData("content")]
    public async Task InvalidRecoveryProvenanceRetainsTrustedUnknownAndDisablesContinuation(string mismatch)
    {
        var ports = new Ports(); var original = ports.Original;
        if (mismatch == "operation") ports.Entry = ports.Entry with { OperationId = Guid.NewGuid() };
        if (mismatch == "backend") ports.Entry = ports.Entry with { Backend = DocumentSaveBackend.NativeArchive };
        if (mismatch == "identity") ports.Entry = ports.Entry with { Identities = new(999, 998) };
        ports.Missing = mismatch == "missing"; ports.ContentMissing = mismatch == "content";
        await using var coordinator = ports.Coordinator(); await using var model = new DocumentSaveCompletionViewModel(original.OperationId,
            coordinator, new Prompt(), NullLogger<DocumentSaveCompletionViewModel>.Instance, original);
        await model.RecoverCommand.ExecuteAsync(); Assert.False(model.ContinueCommand.CanExecute(null)); Assert.Null(model.Review);
        Assert.Equal(original.Identities, model.Result!.Identities); Assert.Equal(original.Backend, model.Result.Backend);
        Assert.False(model.Result.IsComplete); Assert.Equal(0, ports.Effects); Assert.Equal(0, ports.ForbiddenCalls);
    }

    [Fact]
    public async Task PromptCloseCancelsAndDrainsBeforeClosedAndCoordinatorRemainsBorrowed()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        var prompt = new Prompt { Accept = true, Hold = true }; var model = Model(ports, coordinator, prompt);
        await model.RecoverCommand.ExecuteAsync(); var command = model.ContinueCommand.ExecuteAsync();
        await prompt.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await command; Assert.True(prompt.Drained); Assert.Equal(DocumentSaveDialogState.Closed, model.State);
        Assert.False(model.ContinueCommand.CanExecute(null)); Assert.Equal(0, ports.Effects);
        var actual = await coordinator.RecoverAsync(ports.Entry.OperationId, CancellationToken.None);
        Assert.Equal(DocumentSaveIssue.FinalizationIncomplete, actual.Issue); Assert.Equal(0, ports.ForbiddenCalls);
    }

    [Fact]
    public async Task CancelledActiveReadDrainsWithoutDiscardingOriginalHandle()
    {
        var ports = new Ports { HoldProbe = true }; await using var coordinator = ports.Coordinator();
        var model = Model(ports, coordinator, new Prompt()); var read = model.RecoverCommand.ExecuteAsync();
        await ports.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        await read; Assert.True(ports.ProbeDrained); Assert.Equal(ports.Original.OperationId, model.Result!.OperationId);
        Assert.Equal(DocumentSaveDialogState.Closed, model.State); Assert.Equal(0, ports.Effects);
    }

    [Fact]
    public async Task NativeCapabilityRemainsReadonlyAndDoesNotCallOptionalPorts()
    {
        var ports = new Ports(); ports.Entry = ports.Entry with { Backend = DocumentSaveBackend.NativeArchive };
        await using var coordinator = ports.Coordinator(native: true); await using var model = Model(ports, coordinator, new Prompt());
        Assert.False(model.ReviewCommand.CanExecute(null)); Assert.False(model.ContinueCommand.CanExecute(null));
        await model.RecoverCommand.ExecuteAsync(); Assert.NotNull(model.Result); Assert.Contains("недоступно", model.CapabilityStatus);
        Assert.Equal(0, ports.Effects); Assert.Equal(0, ports.ForbiddenCalls);
    }

    private static DocumentSaveStandViewModel Root(StandInteraction interaction) => new(interaction, NullLogger<DocumentSaveStandViewModel>.Instance);
    [Fact]
    public async Task MissingJournalAfterPartialCheckClearsApprovalWithoutRelabellingKnownContent()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator(); await using var model = Model(ports, coordinator, new Prompt());
        await model.RecoverCommand.ExecuteAsync(); var trusted = model.Result; ports.Missing = true;
        await model.RecoverCommand.ExecuteAsync(); Assert.Same(trusted, model.Result); Assert.Null(model.Review);
        Assert.Contains("Запись сохранения не найдена", model.Status); Assert.False(model.ContinueCommand.CanExecute(null));
        Assert.Equal(0, ports.Effects);
    }

    [Fact]
    public async Task MissingJournalDoesNotMakeRetainedCompleteReceiptACurrentSuccessfulCheck()
    {
        var ports = new Ports { Missing = true }; await using var coordinator = ports.Coordinator();
        var complete = ports.Original with
        {
            Outcome = DocumentSaveOutcome.Committed,
            Phase = DocumentSavePhase.Completed,
            Completed = DocumentSaveRequiredSteps.PropertiesAndPersons
        };
        await using var model = new DocumentSaveCompletionViewModel(complete.OperationId, coordinator, new Prompt(),
            NullLogger<DocumentSaveCompletionViewModel>.Instance, complete);
        Assert.False(model.HasCurrentResult); await model.RecoverCommand.ExecuteAsync();
        Assert.Same(complete, model.Result); Assert.False(model.HasCurrentResult); Assert.Null(model.Review);
        Assert.Contains("Запись сохранения не найдена", model.Status); Assert.Contains("предыдущим", model.ContentStatus);
        Assert.False(model.ContinueCommand.CanExecute(null)); Assert.Equal(0, ports.Effects);
    }

    [Fact]
    public async Task RootKeepsHistoricalCompleteHandleWithoutClaimingFailedOrCancelledCheckSucceeded()
    {
        var interaction = new StandInteraction { NoCurrentRecovery = true };
        interaction.Observation = interaction.Observation with
        {
            Outcome = DocumentSaveOutcome.Committed,
            Phase = DocumentSavePhase.Completed,
            Completed = DocumentSaveRequiredSteps.PropertiesAndPersons
        };
        await using var root = Root(interaction); await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        await root.RecoverCommand.ExecuteAsync(); Assert.Same(interaction.Observation, root.LastSaveResult);
        Assert.Contains("Предыдущая попытка", root.Status); Assert.DoesNotContain("действия завершены", root.Status);
    }

    [Theory]
    [InlineData(DocumentSaveOutcome.NotStarted)]
    [InlineData(DocumentSaveOutcome.Rejected)]
    public async Task RootDoesNotLabelProvenNoEffectRejectionAsPartialSave(DocumentSaveOutcome outcome)
    {
        var interaction = new StandInteraction(); interaction.Observation = interaction.Observation with
        { Outcome = outcome, Phase = DocumentSavePhase.Accepted, Identities = null };
        await using var root = Root(interaction); await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.Same(interaction.Observation, root.LastSaveResult); Assert.Contains("не выполнено", root.Status);
        Assert.DoesNotContain("частично", root.Status); Assert.True(root.RecoverCommand.CanExecute(null));
    }

    [Fact]
    public async Task ApprovedFreshReviewCarriesCurrentCountryWarnings()
    {
        var ports = new Ports { CountryWarning = true }; await using var coordinator = ports.Coordinator();
        var prompt = new Prompt { Accept = true }; await using var model = Model(ports, coordinator, prompt);
        await model.RecoverCommand.ExecuteAsync(); await model.ContinueCommand.ExecuteAsync();
        Assert.Equal(new[] { DocumentPropertyIssue.CountryMismatch }, ports.Approval!.Confirmations.ToArray());
        Assert.Same(prompt.Last, ports.Approval.Review); Assert.Equal(1, ports.Effects); Assert.True(model.Result!.IsComplete);
    }

    [Fact]
    public async Task ConfirmationListsExactMissingTargetsWithoutRawPrivateRequisitesOrConfirmedGroups()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        var original = await coordinator.ReadCompletionAsync(ports.Entry.OperationId, CancellationToken.None);
        var review = original with
        {
            Required = DocumentSaveRequiredSteps.PropertiesAndPersons | DocumentSaveRequiredSteps.Links | DocumentSaveRequiredSteps.FaxAssociation,
            OriginalProperties = original.OriginalProperties with { Values = original.OriginalProperties.Values with { Name = "private-canary" }, EditablePersonIds = [3, 4] },
            Links = [new(original.Content.Properties with { DocumentId = 22 }, CatalogLinkDirection.Bases, 3, true)],
            Fax = new(1001, true)
        };
        var captions = DocumentSaveCompletionViewModel.CompletionDetails(review);
        Assert.Contains("Лицо: 3", captions); Assert.Contains("Лицо: 4", captions);
        Assert.Contains("Основание: документ 22; поле 3 (уже есть)", captions); Assert.Contains("Входящий факс: 1001", captions);
        Assert.DoesNotContain("private-canary", string.Join("\n", captions));
        var prefix = review with { Content = review.Content with { Completed = DocumentSaveRequiredSteps.PropertiesAndPersons | DocumentSaveRequiredSteps.Links } };
        Assert.Equal("Входящий факс: 1001", Assert.Single(DocumentSaveCompletionViewModel.CompletionDetails(prefix)));
    }

    [Fact]
    public async Task ClosingDuringSubmittedCompletionRetainsLateActualCompleteObservation()
    {
        var ports = new Ports { CompleteAfterCancellation = true }; await using var coordinator = ports.Coordinator();
        var model = Model(ports, coordinator, new Prompt { Accept = true }); await model.RecoverCommand.ExecuteAsync();
        var command = model.ContinueCommand.ExecuteAsync(); await ports.EffectEntered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); await command;
        Assert.True(model.Result!.IsComplete); Assert.Equal(DocumentSaveDialogState.Closed, model.State);
        Assert.Equal(1, ports.Effects); Assert.Equal(0, ports.ForbiddenCalls);
    }
    [Fact]
    public async Task LateObservedIdentitiesCannotRetargetAndConfirmedPrefixCannotRegress()
    {
        var ports = new Ports(); await using var coordinator = ports.Coordinator();
        await using var model = new DocumentSaveCompletionViewModel(ports.Entry.OperationId, coordinator, new Prompt(),
            NullLogger<DocumentSaveCompletionViewModel>.Instance, ports.Original with { Identities = null });
        await model.RecoverCommand.ExecuteAsync(); var identities = model.Result!.Identities;
        ports.Entry = ports.Entry with { Identities = new(99, 98) };
        await model.RecoverCommand.ExecuteAsync(); Assert.Equal(identities, model.Result.Identities); Assert.Null(model.Review);
        var prefix = new Ports(); await using var prefixCoordinator = prefix.Coordinator();
        await using var prefixModel = new DocumentSaveCompletionViewModel(prefix.Entry.OperationId, prefixCoordinator, new Prompt(),
            NullLogger<DocumentSaveCompletionViewModel>.Instance, prefix.Original with
            {
                Completed = DocumentSaveRequiredSteps.PropertiesAndPersons,
                Outcome = DocumentSaveOutcome.Committed,
                Phase = DocumentSavePhase.ContentConfirmed
            });
        await prefixModel.RecoverCommand.ExecuteAsync(); Assert.Equal(DocumentSaveRequiredSteps.PropertiesAndPersons, prefixModel.Result!.Completed);
        Assert.Null(prefixModel.Review); Assert.Equal(0, ports.Effects); Assert.Equal(0, prefix.Effects);
    }

    [Fact]
    public async Task FaultyPresentationSubscribersCannotOrphanBusyStateOrOwnedClose()
    {
        var interaction = new StandInteraction(); var root = Root(interaction);
        root.PropertyChanged += (_, _) => throw new InvalidOperationException("Injected view callback failure");
        await root.InitializeCommand.ExecuteAsync(); await root.SaveLocalCommand.ExecuteAsync();
        Assert.True(root.RecoverCommand.CanExecute(null)); Assert.NotNull(root.LastSaveResult);
        Assert.True(await root.PrepareCloseAsync().WaitAsync(TimeSpan.FromSeconds(2))); Assert.Equal(0, interaction.Subscriptions);
        var ports = new Ports(); await using var coordinator = ports.Coordinator(); var model = Model(ports, coordinator, new Prompt());
        model.PropertyChanged += (_, _) => throw new InvalidOperationException("Injected view callback failure");
        await model.RecoverCommand.ExecuteAsync(); Assert.False(model.IsBusy);
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); Assert.Equal(DocumentSaveDialogState.Closed, model.State);
        Assert.Equal(0, ports.Effects);
    }

    private static DocumentSaveCompletionViewModel Model(Ports ports, DocumentSaveCoordinator coordinator, Prompt prompt) =>
        new(ports.Entry.OperationId, coordinator, prompt, NullLogger<DocumentSaveCompletionViewModel>.Instance, ports.Original);

    private sealed class StandInteraction : IDocumentSaveStandInteraction
    {
        public DocumentSaveResult Observation = new(Guid.NewGuid(), DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.ServerReturned,
            new(11, 12), DocumentSaveRequiredSteps.PropertiesAndPersons, 0, DocumentSaveIssue.ReconciliationRequired, [])
        { Backend = DocumentSaveBackend.SimulatorArchive };
        public DocumentSaveResult? Returned, Recovered;
        public bool CancelSave, HoldRecovery, FailDisposeOnce, Drained, NoCurrentRecovery;
        public int Saves, Recoveries, Reopens, Subscriptions;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool CanSaveFax => false; public bool IsAvailable => true;
        public event EventHandler? Changed { add => Subscriptions++; remove => Subscriptions--; }
        public Task InitializeAsync(CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveResult?> SaveLocalAsync(CancellationToken token) { Saves++; return Task.FromResult(CancelSave ? null : Observation); }
        public Task<bool> OpenFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public Task<DocumentSaveResult?> SaveFaxAsync(CancellationToken token) => throw new NotSupportedException();
        public async Task<DocumentSaveResult?> RecoverAsync(DocumentSaveResult original, CancellationToken token)
        {
            Recoveries++; Recovered = original; Entered.TrySetResult();
            if (HoldRecovery) { try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } finally { Drained = true; } }
            return NoCurrentRecovery ? null : Returned ?? original;
        }
        public Task<bool> ReopenAsync(CancellationToken token) { Reopens++; return Task.FromResult(true); }
        public Task<EditingHostDecision> PrepareShutdownAsync(CancellationToken token) { Assert.False(HoldRecovery && !Drained); return Task.FromResult(new EditingHostDecision(true)); }
        public ValueTask DisposeAsync() { if (FailDisposeOnce) { FailDisposeOnce = false; throw new IOException(); } return ValueTask.CompletedTask; }
    }

    private sealed class Prompt : IDocumentSaveCompletionInteraction
    {
        public bool Accept, Hold, Drained; public int Calls; public Action? OnApprove;
        public DocumentSaveCompletionReview? Last;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously), Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<bool> ConfirmAsync(DocumentSaveCompletionReview review, CancellationToken token)
        {
            Calls++; Last = review; Entered.TrySetResult();
            try { if (Hold) await Release.Task.WaitAsync(token); token.ThrowIfCancellationRequested(); OnApprove?.Invoke(); return Accept; }
            finally { Drained = true; }
        }
    }

    private sealed class Ports : IDocumentSaveAdmission, IDocumentSavePreparation, IDocumentSaveStaging, IDocumentSaveJournal,
        IDocumentSaveServer, IDocumentSaveFinalization, IDocumentSaveFollowUps, IDocumentSaveCompletionContinuation
    {
        public DocumentSaveJournalEntry Entry;
        public bool Missing, ContentMissing, HoldProbe, ProbeDrained, Revoked, CountryWarning, CompleteAfterCancellation;
        public int JournalReads, Effects, ForbiddenCalls; public long Revision = 1;
        public DocumentSaveCompletionApproval? Approval;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource EffectEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Ports()
        {
            Entry = new(Guid.NewGuid(), 1, 1, DocumentSaveMode.NewDocument, 1, null, null, DocumentSavePhase.ContentConfirmed,
                new(Guid.NewGuid(), EditingOutputFormat.Pdf, 1, 128, new string('A', 64)), Guid.NewGuid(), new(11, 12),
                DocumentSaveRequiredSteps.PropertiesAndPersons, 0)
            { Backend = DocumentSaveBackend.SimulatorArchive, ExpectedImage = new(null, 0, true) };
        }
        public DocumentSaveResult Original => new(Entry.OperationId, DocumentSaveOutcome.OutcomeUnknown, DocumentSavePhase.ServerReturned,
            Entry.Identities, Entry.Required, 0, DocumentSaveIssue.ReconciliationRequired, [])
        { Backend = Entry.Backend };
        public DocumentSaveCoordinator Coordinator(bool native = false) => new(this, this, this, this, this,
            native ? new UnavailableNativeDocumentSaveBoundary() : this, this, NullLogger<DocumentSaveCoordinator>.Instance, TimeSpan.FromSeconds(5));
        private DocumentSaveProbe Probe()
        {
            var now = new DateTime(2026, 10, 6); var ids = Entry.Identities!;
            return new(ids, 1, Entry.Artifact!, !ContentMissing, Entry.Completed, Entry.Backend,
                new(ids.ImageId, ids.DocumentId, now, 1, now, 1, 0, now, 1, "PDF", 1, 128, null, ""), ids.ImageId,
                new(ids.DocumentId, 1, new(1, "", "", DateOnly.FromDateTime(now), false, ""), now, 1, 1, now, now, [], [], false, false, 0, 0));
        }
        public async Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
        {
            Entered.TrySetResult();
            if (HoldProbe) { try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } finally { ProbeDrained = true; } }
            return Probe();
        }
        public Task<DocumentSaveCompletionReview> ReadCompletionAsync(DocumentSaveJournalEntry entry, CancellationToken token) =>
            Task.FromResult(new DocumentSaveCompletionReview(entry.OperationId, new SimulatorDocumentContext(Guid.NewGuid(), 1), Revision,
                Probe(), entry.Required, entry.Mode, entry.StageToken!.Value, new(new(1, "", "", null, false, ""), false, true, [1]), [], null)
            { RequiredConfirmations = CountryWarning ? [DocumentPropertyIssue.CountryMismatch] : [] });
        public async Task<DocumentSaveRequiredSteps> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token)
        {
            token.ThrowIfCancellationRequested(); Approval = approval;
            if (Revoked || approval.Review.Revision != Revision) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (CompleteAfterCancellation)
            {
                var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                using var registration = token.Register(() => cancelled.TrySetResult()); EffectEntered.TrySetResult(); await cancelled.Task;
            }
            Effects++; Entry = Entry with { Completed = Entry.Required }; return Entry.Required;
        }
        public Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token) { JournalReads++; return Task.FromResult(Missing ? null : Entry); }
        public Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token) => throw new NotSupportedException();
        public Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token) { Entry = entry; return Task.CompletedTask; }
        public Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException("Unexpected save admission"); }
        public Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException(); }
        public Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException(); }
        public Task ReleaseAsync(Guid operationId, CancellationToken token) => Task.CompletedTask;
        public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException(); }
        public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException(); }
        public Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token) { ForbiddenCalls++; throw new InvalidOperationException(); }
    }
}
