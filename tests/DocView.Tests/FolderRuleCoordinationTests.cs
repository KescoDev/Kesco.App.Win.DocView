using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Deadline, cancellation, duplicate command ownership and provider-contract recovery for B05.</summary>
public sealed class FolderRuleCoordinationTests
{
    private static readonly WorkFolderKey Folder = new(1, 11);
    private static readonly FolderRuleSnapshot Rule = new(1, Folder, new("rule", MessageText: "text"), 1, new(2026, 10, 2));
    private static FolderRuleService Service(Fake store, TimeSpan? timeout = null) => new(store, store, store, NullLogger<FolderRuleService>.Instance, timeout);

    [Fact]
    public async Task DeadlineCancelsDependencyAndNeverRetriesAWrite()
    {
        var fake = new Fake { Save = async ct => { await Task.Delay(Timeout.Infinite, ct); return new(FolderRuleOutcome.Completed, Rule); } };
        await Assert.ThrowsAsync<TimeoutException>(() => Service(fake, TimeSpan.FromMilliseconds(20)).SaveAsync(Folder, Rule.Definition, null, default));
        Assert.Equal(1, fake.SaveCalls);
    }
    [Fact]
    public async Task CallerCancellationRemainsCancellationAndConfirmedReceiptSurvivesLateCancellation()
    {
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        var fake = new Fake();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Service(fake).ReadAsync(Folder, new(), cancelled.Token));
        Assert.Equal(0, fake.ReadCalls);
        using var committed = new CancellationTokenSource();
        fake.Save = _ => { committed.Cancel(); return Task.FromResult(new FolderRuleWriteResult(FolderRuleOutcome.Completed, Rule)); };
        Assert.Equal(Rule, (await Service(fake).SaveAsync(Folder, Rule.Definition, null, committed.Token)).Rule);
        Assert.Equal(1, fake.SaveCalls);
    }
    [Fact]
    public async Task ProviderCannotReturnOutOfScopeTransitionsOrUnboundedPreview()
    {
        var fake = new Fake
        {
            Apply = _ => Task.FromResult(new FolderRuleApplyResult(FolderRuleOutcome.Completed, 1,
            new(1, 0, 0) { Changes = [new(1001, new(2, 1011), true)] }))
        };
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(fake).ApplyAsync(new(Rule, new(1), false), default));
        fake.Preview = _ => Task.FromResult(new FolderRulePreview(FolderRuleOutcome.Completed, 1001));
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(fake).PreviewAsync(new(Rule, new(1), false), default));
    }
    [Fact]
    public async Task DuplicateSaveSharesTheOwnedTaskAndCloseCancelsAndDrainsIt()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fake = new Fake { Save = async ct => { entered.SetResult(); await Task.Delay(Timeout.Infinite, ct); return new(FolderRuleOutcome.Completed, Rule); } };
        var controller = new FolderRulesViewModel(Folder, "test", Service(fake), new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance));
        await controller.LoadAsync(); var draft = controller.BeginEdit(controller.Items.Single()); draft.Name = "changed";
        var first = controller.SaveAsync(draft); await entered.Task;
        Assert.Same(first, controller.SaveAsync(draft));
        await controller.DisposeAsync(); await first;
        Assert.False(controller.IsBusy); Assert.True(controller.IsUncertain); Assert.Equal(1, fake.SaveCalls);
        await controller.DisposeAsync();
    }
    [Fact]
    public async Task AtomicDeleteDoesNotDeleteTheFirstRuleWhenTheSecondRevisionIsStale()
    {
        var store = new SimulatedArchiveReader(); var service = new FolderRuleService(store, store, store, NullLogger<FolderRuleService>.Instance);
        var first = (await service.SaveAsync(Folder, new("first", MessageText: "one"), null, default)).Rule!;
        var second = (await service.SaveAsync(Folder, new("second", MessageText: "two"), null, default)).Rule!;
        await service.SaveAsync(Folder, second.Definition with { Name = "changed" }, second, default);
        Assert.Equal(FolderRuleOutcome.Stale, (await service.DeleteAsync([first, second], default)).Outcome);
        Assert.Equal(2, (await service.ReadAsync(Folder, new(), default))!.Items.Count);
    }
    [Fact]
    public async Task SubtypesSynonymsAndNegativeFactsAreConjunctive()
    {
        var store = new SimulatedArchiveReader();
        store.SetFolderRuleFacts(new(1002, 2, [new(2, [1], "needle")], new HashSet<int> { 2 }, new HashSet<int> { 3 }));
        store.SetFolderRuleFacts(new(1003, 5, [new(2, [1], "needle")], new HashSet<int>(), new HashSet<int> { 4 }));
        var service = new FolderRuleService(store, store, store, NullLogger<FolderRuleService>.Instance);
        var definition = new FolderRuleDefinition("desc", TypeId: 1, MessageText: "needle", NotSignerId: 1, NotPersonId: 4);
        var rule = (await service.SaveAsync(Folder, definition, null, default)).Rule!;
        Assert.Equal(new[] { 1002 }, (await service.PreviewAsync(new(rule, new(1), false), default)).Sample);
        var exact = (await service.SaveAsync(Folder, definition with { TypeExpansion = FolderRuleTypeExpansion.Exact }, rule, default)).Rule!;
        Assert.Equal(0, (await service.PreviewAsync(new(exact, new(1), false), default)).Matched);
        var synonyms = (await service.SaveAsync(Folder, new("syn", TypeId: 4, TypeExpansion: FolderRuleTypeExpansion.Synonyms, MessageText: "needle"), null, default)).Rule!;
        Assert.Equal(new[] { 1003 }, (await service.PreviewAsync(new(synonyms, new(1), false), default)).Sample);
    }
    [Fact]
    public async Task Original_acknowledgement_closes_apply_refreshes_workspace_and_never_invents_history()
    {
        var fake = new Fake
        {
            Preview = _ => Task.FromResult(new FolderRulePreview(FolderRuleOutcome.Completed) { UsesAuthorizedViewScope = true }),
            Apply = _ => Task.FromResult(new FolderRuleApplyResult(FolderRuleOutcome.AppliedWithoutTransitionReceipt))
        };
        var archive = new SimulatedArchiveReader();
        await using var history = new WorkHistoryViewModel(new(new(archive, NullLogger<WorkBatchService>.Instance)));
        await using var model = new FolderRulesViewModel(Folder, "test", Service(fake), new(archive, NullLogger<ArchiveBrowser>.Instance), history);
        await model.LoadAsync(); await model.BeginApplyAsync(model.Items.Single()); await model.PreviewAsync(new(1), false);
        Assert.Contains("другие", model.Status); Assert.True(model.CanApply(new(1), false));
        await model.ApplyAsync(new(1), false);
        Assert.Equal(1, model.AppliedVersion); Assert.Null(model.Applying); Assert.True(model.NeedsWorkspaceRefresh);
        Assert.False(model.IsUncertain); Assert.Empty(history.Undo); Assert.Contains("недоступно", model.Status);
        fake.Apply = _ => Task.FromResult(new FolderRuleApplyResult(FolderRuleOutcome.AppliedWithoutTransitionReceipt, 1, new(1, 0, 0)));
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(fake).ApplyAsync(new(Rule, new(1), false), default));
    }

    private sealed class Fake : IFolderRuleReader, IFolderRuleWriter, IFolderRuleApplication
    {
        internal int ReadCalls, SaveCalls;
        internal Func<CancellationToken, Task<FolderRuleWriteResult>> Save = _ => Task.FromResult(new FolderRuleWriteResult(FolderRuleOutcome.Completed, Rule));
        internal Func<CancellationToken, Task<FolderRulePreview>> Preview = _ => Task.FromResult(new FolderRulePreview(FolderRuleOutcome.Completed));
        internal Func<CancellationToken, Task<FolderRuleApplyResult>> Apply = _ => Task.FromResult(new FolderRuleApplyResult(FolderRuleOutcome.Completed, 0, new(0, 0, 0)));
        public Task<FolderRulePage?> ReadAsync(WorkFolderKey folder, PageRequest page, CancellationToken token)
        { ReadCalls++; return Task.FromResult<FolderRulePage?>(new([Rule], false)); }
        public Task<FolderRuleWriteResult> SaveAsync(WorkFolderKey folder, FolderRuleDefinition definition, FolderRuleSnapshot? original, CancellationToken token)
        { SaveCalls++; return Save(token); }
        public Task<FolderRuleDeleteResult> DeleteRulesAsync(IReadOnlyList<FolderRuleSnapshot> originals, CancellationToken token) => throw new NotSupportedException();
        public Task<FolderRulePreview> PreviewAsync(FolderRuleApplyRequest request, CancellationToken token) => Preview(token);
        public Task<FolderRuleApplyResult> ApplyAsync(FolderRuleApplyRequest request, CancellationToken token) => Apply(token);
    }
}
