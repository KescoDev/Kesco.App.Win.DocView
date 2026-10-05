using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Saved-query atomicity, CAS, bounded reads and explicit GUI confirmation independent of SQL/WPF.</summary>
public sealed class SavedQueryTests
{
    private const string Xml = "<Options><Option name='КодДокумента' value='1'/></Options>";
    private static SavedQueryService Service(ISavedQueryStore store) => new(store, new LegacySearchXmlAdapter(), NullLogger<SavedQueryService>.Instance);
    private static FoundSearchViewModel Controller(ISavedQueryStore store) => new(new(new SimulatedFoundSearchStore([new(1, "one", "type", "", null)]), NullLogger<FoundSearchService>.Instance), savedQueries: Service(store));
    [Fact]
    public async Task OriginalXmlSaveAsRenameAndAtomicConfirmedOverwriteRetainSourceIdentity()
    {
        using var store = new SimulatedSavedQueryStore(); var service = Service(store);
        string original = "<Options> <Option name='находится в Работе' value='42'/> <Option name='future'/> </Options>";
        var saved = await service.SaveAsync(new("first", original), default); var source = (await service.ReadAsync(saved.Id!.Value, default))!;
        Assert.Equal(original, source.Xml);
        var other = await service.SaveAsync(new("other", Xml), default);
        var conflict = await service.SaveAsync(new("other", original, source), default);
        Assert.Equal(SavedQueryOutcome.NameConflict, conflict.Outcome); Assert.Equal(other.Id, conflict.Conflict!.Id);
        Assert.Equal(2, (await service.ListAsync(new(), default)).Items.Count);
        var overwrite = await service.SaveAsync(new("other", original, source, conflict.Conflict), default);
        Assert.Equal(source.Id, overwrite.Id); Assert.Single((await service.ListAsync(new(), default)).Items);
        Assert.Null(await service.ReadAsync(other.Id!.Value, default));
        Assert.Equal(original, (await service.ReadAsync(source.Id, default))!.Xml);
        Assert.Equal(SavedQueryOutcome.Changed, (await service.DeleteAsync(source, default)).Outcome);
        var current = (await service.ReadAsync(source.Id, default))!;
        Assert.Equal(SavedQueryOutcome.Completed, (await service.DeleteAsync(current, default)).Outcome);
        Assert.Empty((await service.ListAsync(new(), default)).Items);
    }
    [Fact]
    public async Task SourceAndConflictChangesNeverEraseNewerContent()
    {
        using var store = new SimulatedSavedQueryStore([new(1, "source", Xml), new(2, "target", Xml)]);
        var source = (await store.ReadAsync(1, default))!; var target = (await store.ReadAsync(2, default))!;
        await store.SaveAsync(new("target", "<Options/>", target), default);
        Assert.Equal(SavedQueryOutcome.Changed, (await store.SaveAsync(new("target", Xml, source, target), default)).Outcome);
        Assert.Equal("<Options/>", (await store.ReadAsync(2, default))!.Xml); Assert.Equal(source, await store.ReadAsync(1, default));
        await store.SaveAsync(new("source", "<Options/>", source), default);
        Assert.Equal(SavedQueryOutcome.Changed, (await store.SaveAsync(new("renamed", Xml, source), default)).Outcome);
        Assert.Equal(SavedQueryOutcome.Changed, (await store.DeleteAsync(source, default)).Outcome);
    }
    [Fact]
    public async Task DuplicateNamesUnrepresentableInputAndCancellationDoNotMutateState()
    {
        using var store = new SimulatedSavedQueryStore([new(1, "same", Xml), new(2, "SAME", Xml)], text => !text.Contains("😀", StringComparison.Ordinal));
        Assert.Equal(SavedQueryOutcome.AmbiguousName, (await store.SaveAsync(new("same", Xml), default)).Outcome);
        Assert.Equal(SavedQueryOutcome.EncodingUnsupported, (await store.SaveAsync(new("emoji", "<Options value='😀'/>"), default)).Outcome);
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.SaveAsync(new("new", Xml), cancelled.Token));
        Assert.Equal(2, (await store.ListAsync(new(), default)).Items.Count);
    }
    [Fact]
    public async Task MalformedEnvelopeIsRejectedButReviewableConditionsAreSavedUnchanged()
    {
        using var store = new SimulatedSavedQueryStore(); var service = Service(store);
        await Assert.ThrowsAsync<ArgumentException>(() => service.SaveAsync(new("bad", "<Options>"), default));
        string xml = "<Options><Option name='Дата' min='broken'/></Options>";
        var receipt = await service.SaveAsync(new("draft", xml), default);
        Assert.Equal(xml, (await service.ReadAsync(receipt.Id!.Value, default))!.Xml);
    }
    [Fact]
    public async Task ControllerConfirmationIsExplicitAndInvalidatedByEditing()
    {
        using var store = new SimulatedSavedQueryStore([new(1, "existing", Xml)]);
        await using var controller = Controller(store); await controller.RefreshSavedAsync();
        await controller.SaveQueryAsync("existing", "<Options/>", saveAs: true);
        Assert.True(controller.CanConfirmSavedChange); Assert.Equal(Xml, (await store.ReadAsync(1, default))!.Xml);
        controller.InvalidateSavedConfirmation(); await controller.ConfirmSavedChangeAsync();
        Assert.Equal(Xml, (await store.ReadAsync(1, default))!.Xml);
        await controller.SaveQueryAsync("existing", "<Options/>", saveAs: true); await controller.ConfirmSavedChangeAsync();
        Assert.Equal("<Options/>", controller.OpenedQuery!.Xml);
        controller.RequestDeleteSaved(); Assert.NotEmpty((await store.ListAsync(new(), default)).Items);
        await controller.ConfirmSavedChangeAsync(); Assert.Empty((await store.ListAsync(new(), default)).Items);
    }
    [Fact]
    public async Task RefreshNeverRebasesStaleEditorOntoAnotherSessionsChanges()
    {
        using var store = new SimulatedSavedQueryStore([new(1, "existing", Xml)]);
        await using var controller = Controller(store); await controller.OpenSavedAsync(1);
        await store.SaveAsync(new("changed", "<Options/>", controller.OpenedQuery), default);
        await controller.RefreshSavedAsync(); Assert.Null(controller.OpenedQuery); Assert.Contains("заново", controller.SavedStatus);
    }
    [Fact]
    public async Task NamePaginationAndConcurrentCreationRemainBoundedAndDoNotDuplicate()
    {
        using var store = new SimulatedSavedQueryStore(Enumerable.Range(1, 125).Select(id => new SavedQuerySnapshot(id, $"query-{id:000}", Xml)));
        var first = await store.ListAsync(new(), default); Assert.Equal(100, first.Items.Count); Assert.True(first.HasMore);
        var next = await store.ListAsync(new(100), default); Assert.Equal(25, next.Items.Count); Assert.False(next.HasMore);
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => store.SaveAsync(new("unique", Xml), default)));
        Assert.Single(results, x => x.Outcome == SavedQueryOutcome.Completed); Assert.Equal(9, results.Count(x => x.Outcome == SavedQueryOutcome.NameConflict));
    }

    [Fact]
    public async Task LostCommitResponseBlocksAnotherWriteUntilAnExplicitAuthoritativeRefresh()
    {
        using var store = new FaultingStore { LoseSaveResponse = true };
        await using var controller = Controller(store);
        await controller.SaveQueryAsync("committed", Xml, saveAs: true);
        Assert.True(controller.SavedRequiresReconciliation);
        Assert.Null(controller.OpenedQuery);
        await controller.SaveQueryAsync("duplicate", Xml, saveAs: true);
        Assert.Equal(1, store.SaveCalls);
        await controller.RefreshSavedAsync();
        Assert.False(controller.SavedRequiresReconciliation);
        Assert.Single(controller.SavedItems);
        await controller.OpenSavedAsync(controller.SavedItems[0].Id);
        Assert.Equal(Xml, controller.OpenedQuery!.Xml);
    }

    [Fact]
    public async Task ConfirmedCommitSurvivesFailedFollowupReadAndCancelledPendingWriteIsDrainedOnClose()
    {
        using var store = new FaultingStore { FailList = true };
        await using var controller = Controller(store);
        await controller.SaveQueryAsync("committed", Xml, saveAs: true);
        Assert.Equal(Xml, controller.OpenedQuery!.Xml);
        Assert.True(controller.SavedRequiresReconciliation);
        store.FailList = false;
        await controller.RefreshSavedAsync();
        Assert.False(controller.SavedRequiresReconciliation);
        store.WaitBeforeSave = true;
        var write = controller.SaveQueryAsync("cancelled", Xml, saveAs: true);
        await store.SaveEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await controller.DisposeAsync();
        await write;
        Assert.Single((await store.Inner.ListAsync(new(), default)).Items);
        Assert.False(controller.IsBusy);
    }

    [Fact]
    public async Task RenameKeepsMalformedOriginalXmlAndExplicitConflictContinuationKeepsRenameKind()
    {
        using var store = new FaultingStore();
        var source = await store.Inner.SaveAsync(new("source", "<malformed-original"), default);
        await store.Inner.SaveAsync(new("target", "<Options/>"), default);
        await using var viewModel = Controller(store); await viewModel.OpenSavedAsync(source.Id!.Value);
        await viewModel.SaveQueryAsync("target", "unused", renameOnly: true);
        Assert.True(viewModel.CanConfirmSavedChange); Assert.True(store.LastWrite!.RenameOnly);
        await viewModel.ConfirmSavedChangeAsync();
        Assert.True(store.LastWrite!.RenameOnly); Assert.Equal("<malformed-original", viewModel.OpenedQuery!.Xml);
        Assert.Equal("target", viewModel.OpenedQuery.Name);
    }

    [Fact]
    public async Task ObservedPartialSourceWriteIsRetainedAndQuarantinedUntilExplicitRefresh()
    {
        using var store = new FaultingStore(); var source = await store.Inner.SaveAsync(new("source", Xml), default);
        await using var viewModel = Controller(store); await viewModel.OpenSavedAsync(source.Id!.Value);
        store.LoseSaveResponse = true; store.ObservedSteps = SavedQueryConfirmedSteps.SourceWritten;
        await viewModel.SaveQueryAsync("renamed", "unused", renameOnly: true);
        Assert.True(viewModel.SavedRequiresReconciliation); Assert.Equal("renamed", viewModel.OpenedQuery!.Name);
        Assert.Equal(Xml, viewModel.OpenedQuery.Xml); Assert.Contains("не завершена", viewModel.SavedStatus);
        Assert.Equal(0, viewModel.SavedWriteVersion);
        await viewModel.SaveQueryAsync("must-not-retry", Xml, saveAs: true); Assert.Equal(1, store.SaveCalls);
        store.LoseSaveResponse = false; await viewModel.RefreshSavedAsync();
        Assert.False(viewModel.SavedRequiresReconciliation); Assert.Equal("renamed", viewModel.OpenedQuery!.Name);
    }

    private sealed class FaultingStore : ISavedQueryStore, IDisposable
    {
        internal SimulatedSavedQueryStore Inner { get; } = new();
        internal bool LoseSaveResponse, FailList, WaitBeforeSave;
        internal int SaveCalls;
        internal SavedQueryWrite? LastWrite;
        internal SavedQueryConfirmedSteps ObservedSteps;
        internal TaskCompletionSource SaveEntered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<SavedQueryPage> ListAsync(PageRequest page, CancellationToken token) => FailList
            ? Task.FromException<SavedQueryPage>(new SavedQueryException(Guid.NewGuid(), false)) : Inner.ListAsync(page, token);
        public Task<SavedQuerySnapshot?> ReadAsync(int id, CancellationToken token) => Inner.ReadAsync(id, token);
        public async Task<SavedQueryReceipt> SaveAsync(SavedQueryWrite request, CancellationToken token)
        {
            SaveCalls++; LastWrite = request;
            if (WaitBeforeSave) { SaveEntered.TrySetResult(); await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            var receipt = await Inner.SaveAsync(request, token);
            if (LoseSaveResponse) throw new SavedQueryException(Guid.NewGuid(), true, ObservedSteps,
                ObservedSteps.HasFlag(SavedQueryConfirmedSteps.SourceWritten) ? receipt.Id : null);
            return receipt;
        }
        public Task<SavedQueryReceipt> DeleteAsync(SavedQuerySnapshot expected, CancellationToken token) => Inner.DeleteAsync(expected, token);
        public void Dispose() => Inner.Dispose();
    }
}
