using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.DocumentPropertyRulesTests;

namespace DocView.Tests;

/// <summary>Portable B11 state/ownership tests: detached edits, explicit prompts, uncertain writes and post-commit history.</summary>
public sealed class DocumentActionViewModelTests
{
    [Fact]
    public async Task ConstructionAndInvisiblePeopleHaveNoIoAndCancelRestoresDetachedDraft()
    {
        await using var f = new Fixture(); await using var model = f.Properties();
        Assert.Equal(DocumentPropertyEditorState.Empty, model.State); Assert.Equal(0, f.People.Reads); Assert.Equal(0, f.Similar.Reads);
        await model.LoadCommand.ExecuteAsync(); Assert.Equal(DocumentPropertyEditorState.Viewing, model.State);
        model.Description = "Ignored outside edit"; Assert.Equal("Description", model.Description);
        await model.EditCommand.ExecuteAsync(); model.Description = "Detached"; model.SelectPersons([12]);
        Assert.Equal("Description", f.PropertyStore.Current!.Values.Description); Assert.Equal(0, f.People.Reads);
        await model.CancelEditCommand.ExecuteAsync(); Assert.Equal("Description", model.Description); Assert.Equal(new[] { 11, 12 }, model.EditablePersonIds);
        Assert.Equal(0, f.PropertyStore.Saves); Assert.Empty(f.History.Undo);
    }
    [Fact]
    public async Task DescriptionSaveRegistersOneWholeActionAndActualReceipt()
    {
        await using var f = new Fixture(); await using var model = f.Properties(); await EditAsync(model);
        model.Description = "Updated"; await model.SaveCommand.ExecuteAsync();
        Assert.Equal(DocumentPropertyEditorState.Viewing, model.State); Assert.Equal("Updated", model.Description);
        Assert.Equal(1, f.PropertyStore.Saves); Assert.Equal(DocumentPropertyWriteOutcome.Saved, model.LastReceipt!.Outcome);
        Assert.IsType<DocumentPropertyHistoryEntry>(Assert.Single(f.History.Undo)); Assert.True(model.NeedsRefresh);
    }
    [Theory]
    [InlineData(DocumentPropertyChoice.Cancel)]
    [InlineData(DocumentPropertyChoice.Edit)]
    [InlineData(DocumentPropertyChoice.Accept)]
    public async Task MissingNumberRequiresExplicitNoNumberAndPreservesDraftOtherwise(DocumentPropertyChoice decision)
    {
        await using var f = new Fixture(); f.PropertyPrompt.Choice = decision;
        await using var model = f.Properties(); await EditAsync(model); model.Number = "";
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(DocumentPropertyEditorState.Editing, model.State);
        Assert.Equal("", model.Number); Assert.Equal(0, f.PropertyStore.Saves); Assert.Empty(f.History.Undo);
        Assert.Contains(DocumentPropertyIssue.MissingNumber, f.PropertyPrompt.Issues);
    }
    [Fact]
    public async Task NoNumberDecisionRenewsReviewBeforeOneWrite()
    {
        await using var f = new Fixture(); f.PropertyPrompt.Choice = DocumentPropertyChoice.NoNumber;
        await using var model = f.Properties(); await EditAsync(model); model.Number = ""; await model.SaveCommand.ExecuteAsync();
        Assert.True(model.NoNumber); Assert.Equal(DocumentPropertyEditorState.Viewing, model.State); Assert.Equal(1, f.PropertyStore.Saves);
        Assert.Single(f.PropertyPrompt.Issues); Assert.Single(f.History.Undo);
    }
    [Fact]
    public async Task InvalidDateParserStateCannotSaveAnOldValidDate()
    {
        await using var f = new Fixture(); await using var model = f.Properties(); await EditAsync(model);
        model.SetDateInputError(true); Assert.False(model.SaveCommand.CanExecute(null)); await model.SaveCommand.ExecuteAsync(); Assert.Equal(0, f.PropertyStore.Saves);
        model.Date = Today; Assert.False(model.DateInputError); Assert.True(model.SaveCommand.CanExecute(null));
    }
    [Fact]
    public async Task ConflictPreservesDraftAndRequiresExplicitReload()
    {
        await using var f = new Fixture(); await using var model = f.Properties(); await EditAsync(model); model.Description = "My draft";
        f.PropertyStore.Current = f.PropertyStore.Current! with { Values = f.PropertyStore.Current!.Values with { Description = "Concurrent" } };
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(DocumentPropertyEditorState.Conflict, model.State); Assert.Equal("My draft", model.Description);
        Assert.Equal("Concurrent", model.ConflictingSnapshot!.Values.Description); Assert.False(model.SaveCommand.CanExecute(null)); Assert.Equal(0, f.PropertyStore.Saves);
        await model.LoadCommand.ExecuteAsync(); Assert.Equal("Concurrent", model.Description); Assert.Equal(DocumentPropertyEditorState.Viewing, model.State);
    }
    [Fact]
    public async Task LostPropertyReceiptBlocksRepeatedWriteAndSharedHistory()
    {
        await using var f = new Fixture(); f.PropertyStore.ThrowOnWrite = true;
        await using var model = f.Properties(); await EditAsync(model); model.Description = "Wanted"; await model.SaveCommand.ExecuteAsync();
        Assert.Equal(DocumentPropertyEditorState.Uncertain, model.State); Assert.True(f.History.IsUncertain); Assert.True(model.NeedsRefresh);
        await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, f.PropertyStore.Saves); Assert.Null(model.LastReceipt);
    }
    [Fact]
    public async Task VerifiedMetadataWithFailedPersonsShowsPartialStatusAndQuarantinesWholeActionHistory()
    {
        await using var f = new Fixture(); f.PropertyStore.PartialFailure = DocumentPropertyConfirmedSteps.Metadata;
        await using var model = f.Properties(); await EditAsync(model); model.Description = "Partially written";
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(DocumentPropertyEditorState.Uncertain, model.State); Assert.Equal("Partially written", model.Description);
        Assert.Contains("Реквизиты записаны", model.Status); Assert.Contains("Сохранение лиц не подтверждено", model.Status);
        Assert.True(f.History.IsUncertain); Assert.Empty(f.History.Undo); Assert.Null(model.LastReceipt);
        Assert.False(model.SaveCommand.CanExecute(null)); await model.SaveCommand.ExecuteAsync(); Assert.Equal(1, f.PropertyStore.Saves);
        await model.LoadCommand.ExecuteAsync(); Assert.Equal(DocumentPropertyEditorState.Viewing, model.State);
        Assert.Equal("Partially written", model.Description);
    }
    [Fact]
    public async Task ClosingPendingWarningCancelsJoinsAndWritesNothing()
    {
        await using var f = new Fixture(); f.PropertyPrompt.Wait = true;
        var model = f.Properties(); await EditAsync(model); model.Number = ""; var save = model.SaveCommand.ExecuteAsync();
        await f.PropertyPrompt.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); Assert.True(model.IsBusy);
        model.Description = "Ignored while confirming"; Assert.Equal("Description", model.Description);
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); await save;
        Assert.Equal(DocumentPropertyEditorState.Closed, model.State); Assert.True(f.PropertyPrompt.Cancelled); Assert.Equal(0, f.PropertyStore.Saves); Assert.False(f.History.IsBusy);
    }
    [Fact]
    public async Task SimilarMergeIsAnExplicitVisibleHandoffWithoutPropertyOrFoundWrites()
    {
        await using var f = new Fixture(); f.Similar.Items = [new(2, 10, "Other", "Type", "AB-123", Today, "", false)];
        f.Similar.Decision = new(SimilarDocumentChoice.Merge, 2);
        await using var model = f.Properties(); await EditAsync(model); model.Description = "Wanted"; await model.SaveCommand.ExecuteAsync();
        Assert.Equal(DocumentPropertyEditorState.MergeRequested, model.State); Assert.Equal(2, model.PendingMerge!.TargetDocumentId);
        Assert.Equal("Wanted", model.PendingMerge.Review.Draft.Values.Description); Assert.Equal(0, f.PropertyStore.Saves); Assert.Empty(f.History.Undo);
    }
    [Fact]
    public async Task SimilarCapacityWarningKeepsDraftAndDoesNotAuthorizeSaveOrMerge()
    {
        await using var f = new Fixture(); f.Similar.CapacityExceeded = true;
        await using var model = f.Properties(); await EditAsync(model); model.Description = "Retained input";
        await model.SaveCommand.ExecuteAsync();
        Assert.Equal(DocumentPropertyEditorState.Editing, model.State); Assert.Equal("Retained input", model.Description);
        Assert.Contains("Уточните условия", model.Status); Assert.Equal(0, f.PropertyStore.Saves);
        Assert.Empty(f.History.Undo); Assert.False(f.History.IsUncertain); Assert.Null(model.PendingMerge);
        Assert.Null(model.LastReceipt); Assert.False(model.NeedsRefresh);
    }
    [Fact]
    public async Task RefusedRealDocumentPreparationCancelsBeforeChooserAndSigning()
    {
        await using var f = new Fixture(); f.Preparation.Allowed = false; await using var model = f.Signatures(); await model.LoadCommand.ExecuteAsync();
        await model.AddCommand.ExecuteAsync(DocumentSignatureKind.Primary); Assert.Equal(0, f.SignatureStore.Adds); Assert.Equal(0, f.SignaturePrompt.Choices);
        Assert.Equal(DocumentSignatureEditorState.Viewing, model.State); Assert.Empty(f.History.Undo);
    }
    [Fact]
    public async Task OwnSignatureIsRecordedBeforeExplicitMessageEditorAndLeaseIsReleased()
    {
        await using var f = new Fixture(); f.SignaturePrompt.Send = true;
        f.SignaturePrompt.BeforeMessage = () =>
        {
            Assert.IsType<DocumentSignatureHistoryEntry>(Assert.Single(f.History.Undo)); Assert.False(f.History.IsBusy);
            Assert.NotNull(f.SignatureModel!.LastReceipt); throw new IOException("Simulated message editor failure after commit");
        };
        await using var model = f.Signatures(); int refreshes = 0; model.RefreshRequested += (_, _) => refreshes++;
        await model.LoadCommand.ExecuteAsync(); await model.AddCommand.ExecuteAsync(DocumentSignatureKind.Primary);
        Assert.Equal(DocumentSignatureEditorState.FollowupsIncomplete, model.State); Assert.Equal(DocumentSignatureOutcome.Committed, model.LastReceipt!.Outcome);
        Assert.Equal(1, f.SignatureStore.Adds); Assert.Equal(1, f.SignaturePrompt.Messages); Assert.Equal(1, refreshes);
        Assert.False(f.History.IsUncertain); await model.AddCommand.ExecuteAsync(DocumentSignatureKind.Primary); Assert.Equal(1, f.SignatureStore.Adds);
    }
    [Fact]
    public async Task ClosingAcceptedSignatureWriteDrainsAndInvalidatesWithoutAutomaticRetry()
    {
        await using var f = new Fixture(); var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        f.SignatureStore.BeforeAdd = async token => { entered.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, token); };
        var model = f.Signatures(); int refreshes = 0; model.RefreshRequested += (_, _) => refreshes++;
        await model.LoadCommand.ExecuteAsync(); var add = model.AddCommand.ExecuteAsync(DocumentSignatureKind.Primary);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); await add;
        Assert.Equal(DocumentSignatureEditorState.Closed, model.State); Assert.Equal(1, refreshes); Assert.True(f.History.IsUncertain); Assert.Equal(1, f.SignatureStore.Adds);
    }
    [Fact]
    public async Task VerifiedFinancialPrefixShowsSafeCountAndBlocksSignatureReplayAndFalseUndo()
    {
        await using var f = new Fixture(); var before = f.SignatureStore.Current;
        var signature = new DocumentPropertySignature(71, null, 1, 1, Audit, 1, null, null, null, null, null, null);
        f.SignatureStore.Current = before with
        {
            Scope = before.Scope with { ImageId = null },
            Properties = before.Properties with { Signatures = [signature] },
            Rows = [new(71, 1, 1, Audit, DocumentSignatureKind.Final, "", "", "", true)],
            FinancialRevision = "three-confirmation-rows",
            ConfirmationTransactionCount = 3
        };
        f.SignatureStore.RemoveFailure = new("StandFinancialPrefix", true, 3); f.SignaturePrompt.RemoveFinancial = true;
        await using var model = f.Signatures(); await model.LoadCommand.ExecuteAsync(); await model.RemoveCommand.ExecuteAsync(71);
        Assert.Equal(DocumentSignatureEditorState.Uncertain, model.State); Assert.True(f.History.IsUncertain);
        Assert.Contains("финансовых операций: 3", model.Status); Assert.Contains("Снятие подписи не подтверждено", model.Status);
        Assert.Null(model.LastReceipt); Assert.Empty(f.History.Undo); Assert.Empty(f.History.Redo); Assert.True(model.NeedsRefresh);
        Assert.False(model.RemoveCommand.CanExecute(71)); await model.RemoveCommand.ExecuteAsync(71); Assert.Equal(1, f.SignatureStore.Removes);
        Assert.Single(model.Snapshot!.Properties.Signatures); await model.LoadCommand.ExecuteAsync();
        Assert.Equal(DocumentSignatureEditorState.Viewing, model.State); Assert.True(f.History.IsUncertain);
    }

    private static async Task EditAsync(DocumentPropertiesViewModel model) { await model.LoadCommand.ExecuteAsync(); await model.EditCommand.ExecuteAsync(); }
    internal sealed class Fixture : IAsyncDisposable
    {
        internal readonly DocumentPropertyServiceTests.Store PropertyStore = new();
        internal readonly DocumentSignatureServiceTests.Store SignatureStore = new();
        internal readonly PropertyPrompt PropertyPrompt = new();
        internal readonly SimilarPort Similar = new();
        internal readonly PeoplePort People = new();
        internal readonly Preparation Preparation = new();
        internal readonly SignaturePrompt SignaturePrompt = new();
        internal readonly WorkHistoryViewModel History;
        internal readonly DocumentPropertyService PropertyService;
        internal readonly DocumentSignatureService SignatureService;
        internal readonly SignaturePostCommitService Followups;
        internal DocumentSignaturesViewModel? SignatureModel;
        internal Fixture()
        {
            PropertyService = DocumentPropertyServiceTests.Service(PropertyStore); SignatureService = DocumentSignatureServiceTests.Service(SignatureStore);
            var stand = new SimulatedArchiveReader(); var work = new WorkBatchService(stand, NullLogger<WorkBatchService>.Instance);
            var read = new MessageReadService(stand, NullLogger<MessageReadService>.Instance);
            var actions = new DocumentActionHistoryService(PropertyService, SignatureService, NullLogger<DocumentActionHistoryService>.Instance);
            History = new(new(work, messages: read, documents: actions));
            Followups = new(SignatureService, read, work, NullLogger<SignaturePostCommitService>.Instance);
        }
        internal DocumentPropertiesViewModel Properties() => new(PropertyService, PropertyPrompt, DocumentPropertyServiceTests.Scope, 1,
            NullLogger<DocumentPropertiesViewModel>.Instance, History, new(Similar, NullLogger<SimilarDocumentService>.Instance), Similar,
            new(People, NullLogger<DocumentPropertyPersonsService>.Instance));
        internal DocumentSignaturesViewModel Signatures() => SignatureModel = new(SignatureService, Followups, Preparation, SignaturePrompt,
            History, SignatureStore.Current.Scope, 1, NullLogger<DocumentSignaturesViewModel>.Instance);
        public ValueTask DisposeAsync() => History.DisposeAsync();
    }
    internal sealed class PropertyPrompt : IDocumentPropertyInteraction
    {
        internal DocumentPropertyChoice Choice = DocumentPropertyChoice.Accept;
        internal readonly List<DocumentPropertyIssue> Issues = [];
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal bool Wait, Cancelled;
        public async Task<DocumentPropertyChoice> ConfirmAsync(DocumentPropertyReview review, DocumentPropertyIssue issue, CancellationToken token)
        {
            Issues.Add(issue); Entered.TrySetResult();
            if (Wait) try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } catch (OperationCanceledException) { Cancelled = true; throw; }
            return Choice;
        }
    }
    internal sealed class SimilarPort : ISimilarDocumentReader, IDocumentSimilarityInteraction
    {
        internal int Reads;
        internal bool CapacityExceeded;
        internal ImmutableArray<SimilarDocument> Items = [];
        internal SimilarDocumentDecision Decision = new(SimilarDocumentChoice.KeepOwn);
        public Task<SimilarDocumentPage?> ReadAsync(SimilarDocumentQuery query, PageRequest page, CancellationToken token)
        { Reads++; if (CapacityExceeded) throw new SimilarDocumentCapacityException(); return Task.FromResult<SimilarDocumentPage?>(new(Items, false)); }
        public Task<SimilarDocumentDecision> ChooseAsync(SimilarDocumentsViewModel viewModel, CancellationToken token)
        { if (Decision.Choice == SimilarDocumentChoice.Merge) viewModel.Select(Decision.TargetDocumentId); return Task.FromResult(Decision); }
    }
    internal sealed class PeoplePort : IDocumentPropertyPersonsReader
    {
        internal int Reads;
        public Task<DocumentPropertyPersonPage?> ReadAsync(DocumentReadContext context, int documentId, DateOnly? date,
            ImmutableArray<DocumentPropertyPersonIdentity> persons, PageRequest page, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentPropertyPersonPage?>(new([], false)); }
    }
    internal sealed class Preparation : ISignatureDocumentPreparation
    {
        internal bool Allowed = true;
        public Task<bool> PrepareAsync(DocumentSignatureScope scope, CancellationToken token) => Task.FromResult(Allowed);
    }
    internal sealed class SignaturePrompt : IDocumentSignatureInteraction
    {
        internal int Choices, Messages;
        internal bool Send, RemoveFinancial;
        internal Action? BeforeMessage;
        public Task<DocumentSignatureIntent?> ChooseAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureKind kind, CancellationToken token)
        { Choices++; return Task.FromResult<DocumentSignatureIntent?>(new(kind, 1, Send, false)); }
        public Task<DocumentSignatureRemovalChoice> ConfirmRemoveAsync(DocumentSignatureSnapshot snapshot, DocumentSignatureRow row, CancellationToken token) => Task.FromResult(new DocumentSignatureRemovalChoice(true, RemoveFinancial));
        public Task OpenMessageAsync(int documentId, string text, CancellationToken token) { Messages++; BeforeMessage?.Invoke(); return Task.CompletedTask; }
    }
}
