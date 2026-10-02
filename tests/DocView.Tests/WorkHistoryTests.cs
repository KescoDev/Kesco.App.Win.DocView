using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Approved whole-action history: actual transitions only, atomic replay, bounded memory and observed cancellation.</summary>
public sealed class WorkHistoryTests
{
    [Fact]
    public async Task DuplicateDoesNotCreateHistoryOrClearRedoAndKeepsPreexistingMembership()
    {
        var sim = new SimulatedArchiveReader(); var history = new WorkHistory(Service(sim));
        history.RecordAdded((await sim.AddAsync(2001, new(1, 11), default))!);
        await history.ReplayAsync(false, 1, default);
        history.RecordAdded((await sim.AddAsync(1001, new(1), default))!);
        Assert.Empty(history.Undo); Assert.Single(history.Redo);
        Assert.Equal(2, (await sim.ReadAsync(1001, 1, default))!.Placements.Count);
    }
    [Fact]
    public async Task MixedGroupUndoPreservesExistingAndRevertsEveryActualAddition()
    {
        var sim = new SimulatedArchiveReader(); await sim.AddAsync(1001, new(1, 11), default);
        var service = Service(sim); var history = new WorkHistory(service);
        var receipt = (await service.ApplyAsync(new(1, [1001, 1002, 1003], [new(new(1, 11), true)]), default))!;
        history.RecordBatch(receipt); Assert.Equal(2, Assert.IsType<WorkHistoryEntry>(Assert.Single(history.Undo)).Changes.Count);
        await history.ReplayAsync(false, 1, default);
        Assert.Contains((await sim.ReadAsync(1001, 1, default))!.Placements, x => x.Folder.FolderId == 11);
        foreach (int id in new[] { 1002, 1003 }) Assert.DoesNotContain((await sim.ReadAsync(id, 1, default))!.Placements, x => x.Folder.FolderId == 11);
        await history.ReplayAsync(true, 1, default);
        foreach (int id in new[] { 1001, 1002, 1003 }) Assert.Contains((await sim.ReadAsync(id, 1, default))!.Placements, x => x.Folder.FolderId == 11);
    }
    [Fact]
    public async Task EndWorkRestoresAllPlacementsAsOneActionAndPreservesReadMessagesAndUnrelatedNewPlacement()
    {
        var sim = new SimulatedArchiveReader(); var service = Service(sim); var history = new WorkHistory(service);
        var before = (await service.ReadAsync(1, [1001, 1002], default))!;
        history.RecordBatch((await service.ApplyAsync(new(1, [1001, 1002], [], true, true), default))!);
        Assert.Single(history.Undo); Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        var restored = (await service.ReadAsync(1, [1001, 1002], default))!;
        Assert.Equal(Pairs(before), Pairs(restored)); Assert.Empty(restored.UnreadDocumentIds);
        await sim.AddAsync(1001, new(1, 11), default);
        await history.ReplayAsync(true, 1, default);
        Assert.Equal(new(1, 11), Assert.Single((await sim.ReadAsync(1001, 1, default))!.Placements).Folder);
        Assert.Empty((await sim.ReadAsync(1002, 1, default))!.Placements);
    }
    [Fact]
    public async Task MixedAdditionAndRemovalIsOneActionAndReceiptIsCapturedImmutably()
    {
        var sim = new SimulatedArchiveReader(); var service = Service(sim); var history = new WorkHistory(service);
        var before = (await service.ReadAsync(1, [1001, 1002], default))!;
        var receipt = (await service.ApplyAsync(new(1, [1001, 1002], [new(new(1), false), new(new(1, 11), true)]), default))!;
        var mutable = receipt.Changes.ToArray(); history.RecordBatch(receipt with { Changes = mutable }); mutable[0] = new(2001, new(1, 11), false);
        Assert.Single(history.Undo); await history.ReplayAsync(false, 1, default);
        Assert.Equal(Pairs(before), Pairs((await service.ReadAsync(1, [1001, 1002], default))!));
        Assert.Empty((await sim.ReadAsync(2001, 1, default))!.Placements);
    }
    [Fact]
    public async Task RemovalHasHistoryNoOpKeepsRedoAndNewChangesClearRedoWithFiftyActionBound()
    {
        var sim = new SimulatedArchiveReader(); var service = Service(sim); var history = new WorkHistory(service);
        history.RecordBatch((await service.ApplyAsync(new(1, [1001, 1002], [new(new(1, 10), false)]), default))!);
        Assert.Single(history.Undo); await history.ReplayAsync(false, 1, default);
        history.RecordBatch((await service.ApplyAsync(new(1, [1001], [new(new(1, 10), true)]), default))!);
        Assert.Single(history.Redo); Assert.Empty(history.Undo);
        for (int id = 1001; id <= 1055; id++) history.RecordAdded(new(id, new(id - 1000, new(1)), true));
        Assert.Equal(50, history.Undo.Count); Assert.Equal(1006, history.Undo[^1].DocumentId); Assert.Empty(history.Redo);
        history.Clear(); Assert.Empty(history.Undo);
    }
    [Fact]
    public async Task MissingDestinationRejectsWholeActionAndKeepsStack()
    {
        var sim = new SimulatedArchiveReader(); var service = Service(sim); var history = new WorkHistory(service);
        await sim.AddAsync(1001, new(1, 11), default);
        history.RecordBatch((await service.ApplyAsync(new(1, [1001, 1002], [], true), default))!);
        await sim.DeleteAsync(new(1, 11), default);
        Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Single(history.Undo); Assert.Empty(history.Redo);
        Assert.All((await service.ReadAsync(1, [1001, 1002], default))!.Documents, d => Assert.Empty(d.Placements));
    }
    [Fact]
    public async Task EventQueueCoalescesRepeatedCommandsAndDrainsLateConfirmedResult()
    {
        var store = new Store() { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) }; var policy = new WorkHistory(Service(store));
        policy.RecordAdded(new(1001, new(1, new(1)), true)); var controller = new WorkHistoryViewModel(policy);
        var first = controller.ReplayAsync(false); Assert.Same(first, controller.ReplayAsync(false));
        await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2)); var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted);
        Assert.True(store.Token.IsCancellationRequested); store.Completion.SetResult(new(0, 1, 0) { Changes = [new(1001, new(1), false)] }); await first; await close;
        Assert.Equal(1, store.Writes); Assert.Single(controller.Redo); Assert.Empty(controller.Undo);
    }
    [Fact]
    public async Task UncertainResponseBlocksReplayAndClearNeverTouchesData()
    {
        var store = new Store() { Fail = true }; await using var controller = new WorkHistoryViewModel(new WorkHistory(Service(store)));
        controller.RecordAdded(new(1001, new(1, new(1)), true)); await controller.ReplayAsync(false);
        Assert.True(controller.IsUncertain); Assert.False(controller.CanUndo); Assert.Single(controller.Undo);
        await controller.ReplayAsync(false); Assert.Equal(1, store.Writes); controller.Clear(); Assert.False(controller.IsUncertain); Assert.Empty(controller.Undo); Assert.Equal(1, store.Writes);
    }
    [Fact]
    public async Task ConfirmedSingleAndBatchControllersRegisterActualContext()
    {
        var sim = new SimulatedArchiveReader(); await using var history = new WorkHistoryViewModel(new WorkHistory(Service(sim)));
        var browser = new ArchiveBrowser(sim, NullLogger<ArchiveBrowser>.Instance); var creator = new FolderCreator(sim, NullLogger<FolderCreator>.Instance);
        await using (var add = new DocumentWorkViewModel(1, new(sim, NullLogger<DocumentWorkService>.Instance), browser, creator, history))
        { await add.LoadAsync("2001"); await add.AddAsync(new(1, 11)); Assert.Equal(2001, Assert.Single(history.Undo).DocumentId); }
        await using (var end = new WorkBatchViewModel(1, [2001], true, Service(sim), browser, creator, history))
        { await end.LoadAsync(); await end.ApplyAsync(); }
        var change = Assert.Single(Assert.IsType<WorkHistoryEntry>(history.Undo[0]).Changes); Assert.False(change.Present); Assert.Equal(new(1, 11), change.Folder);
        await history.ReplayAsync(false); Assert.Equal(new(1, 11), Assert.Single((await sim.ReadAsync(2001, 1, default))!.Placements).Folder);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(51)]
    public async Task InvalidReplayCountsNeverWrite(int count)
    {
        var store = new Store(); var history = new WorkHistory(Service(store)); history.RecordAdded(new(1001, new(1, new(1)), true));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => history.ReplayAsync(false, count, default)); Assert.Equal(0, store.Writes);
    }
    [Fact]
    public async Task ReplayRejectsDuplicateForeignOrOversizedChangesBeforeProvider()
    {
        var store = new Store(); var service = Service(store);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplayAsync([new(1001, new(1), true), new(1001, new(1), false)], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplayAsync([new(1001, new(1), true), new(1002, new(2), false)], default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReplayAsync(Enumerable.Range(1, 10001).Select(id => new WorkMembershipChange(id, new(1), true)).ToArray(), default));
        Assert.Equal(0, store.Writes);
    }
    private static string[] Pairs(WorkBatchSnapshot state) => state.Documents.SelectMany(d => d.Placements.Select(p => $"{d.DocumentId}/{p.Folder.FolderId}")).Order().ToArray();
    private static WorkBatchService Service(IWorkBatchStore store) => new(store, NullLogger<WorkBatchService>.Instance);
    private sealed class Store : IWorkBatchStore
    {
        internal bool Fail; internal int Writes; internal CancellationToken Token; internal TaskCompletionSource<WorkBatchReceipt?>? Completion;
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<WorkBatchSnapshot?> ReadBatchAsync(int e, IReadOnlyList<int> ids, CancellationToken ct) => Task.FromResult<WorkBatchSnapshot?>(null);
        public Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken ct) => throw new NotSupportedException();
        public async Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken ct)
        { Writes++; Token = ct; Entered.TrySetResult(); if (Fail) throw new DocumentWorkException("synthetic"); return Completion is null ? new(0, 0, 0) : await Completion.Task; }
    }
}
