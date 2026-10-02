using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class WorkBatchTests
{
    [Fact]
    public async Task MixedUntouchedPreservesPartialAndExplicitChecksCopyMoveAndRootOnly()
    {
        var sim = new SimulatedArchiveReader(); await sim.AddAsync(1001, new(1, 11), default);
        await using (var controller = Controller(sim, [1001, 1002]))
        {
            await controller.LoadAsync(); Assert.Null(Choice(controller, 11).Present);
            await controller.ApplyAsync(); Assert.Equal((0, 0, 0), (controller.Receipt!.Added, controller.Receipt.Removed, controller.Receipt.ReadDocuments)); Assert.Empty(controller.Receipt.Changes);
            await controller.LoadAsync(); Choice(controller, 11).Present = true; await controller.ApplyAsync(); Assert.Equal(1, controller.Receipt!.Added);
            await controller.LoadAsync(); Choice(controller, null).Present = false; Choice(controller, 10).Present = false;
            await controller.ApplyAsync(); Assert.Equal(4, controller.Receipt!.Removed);
        }
        var state = await sim.ReadBatchAsync(1, [1001, 1002], default);
        Assert.All(state!.Documents, x => Assert.Equal(new(1, 11), Assert.Single(x.Placements).Folder));
        Assert.Equal(2, state.Documents.Count); Assert.NotNull(await sim.ReadAsync(1001, 1, default));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EndWorkPreservesArchiveAndReadsMessagesOnlyByExplicitChoice(bool read)
    {
        var sim = new SimulatedArchiveReader(); await using var controller = Controller(sim, [1001, 1002], true);
        await controller.LoadAsync(); Assert.Single(controller.Snapshot!.UnreadDocumentIds); controller.ReadMessages = read;
        await controller.ApplyAsync(); Assert.Equal(4, controller.Receipt!.Removed); Assert.Equal(read ? 1 : 0, controller.Receipt.ReadDocuments);
        var state = (await sim.ReadBatchAsync(1, [1001, 1002], default))!;
        Assert.All(state.Documents, x => Assert.Empty(x.Placements)); Assert.Equal(read ? 0 : 1, state.UnreadDocumentIds.Count);
        Assert.Equal(2, state.Documents.Count);
    }
    [Fact]
    public async Task QueueCapturesSelectionCoalescesDuplicatesAndDrainsLateCommitOnClose()
    {
        var sim = new SimulatedArchiveReader(); var store = new Store(sim) { Completion = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        int[] ids = [1001, 1002]; var controller = Controller(sim, ids, true, store); ids[0] = 2001;
        await controller.LoadAsync(); var first = controller.ApplyAsync(); Assert.Same(first, controller.ApplyAsync()); Assert.Same(first, controller.LoadAsync());
        await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        var close = controller.DisposeAsync().AsTask(); Assert.False(close.IsCompleted); Assert.True(store.Token.IsCancellationRequested);
        Assert.Equal(new[] { 1001, 1002 }, store.Request!.DocumentIds); store.Completion.SetResult(new(0, 4, 0)
        { Changes = [new(1001, new(1), false), new(1001, new(1, 10), false), new(1002, new(1), false), new(1002, new(1, 10), false)] });
        await first; await close; Assert.Equal(1, store.Writes); Assert.Equal(4, controller.Receipt!.Removed); Assert.True(controller.RequiresOwnerRefresh);
    }
    [Fact]
    public async Task LostResponseRequiresReadAndNeverAutomaticallyRetries()
    {
        var sim = new SimulatedArchiveReader(); var store = new Store(sim) { LoseResponse = true }; await using var controller = Controller(sim, [1001], true, store);
        await controller.LoadAsync(); await controller.ApplyAsync(); Assert.True(controller.RequiresRefresh); Assert.False(controller.CanApply);
        await controller.ApplyAsync(); Assert.Equal(1, store.Writes); await controller.LoadAsync(); Assert.Empty(Assert.Single(controller.Snapshot!.Documents).Placements);
        Assert.False(controller.CanApply);
    }
    [Fact]
    public async Task CreatingDestinationPreservesStagedChecksAndCapturedDocuments()
    {
        var sim = new SimulatedArchiveReader(); await using var controller = Controller(sim, [1001]); await controller.LoadAsync();
        Choice(controller, null).Present = false; var editor = controller.BeginCreateFolder(new(1, 11));
        Assert.False(controller.CanApply); await controller.LoadAsync(); Assert.NotNull(controller.Snapshot);
        await editor.SaveAsync("batch destination"); await controller.CompleteCreateFolderAsync(editor);
        Assert.False(Choice(controller, null).Present); Choice(controller, editor.SavedFolder!.Key.FolderId).Present = true; await controller.ApplyAsync();
        Assert.Equal((1, 1, 0), (controller.Receipt!.Added, controller.Receipt.Removed, controller.Receipt.ReadDocuments)); Assert.True(controller.RequiresOwnerRefresh);
    }
    [Fact]
    public async Task UnavailableMemberInvalidatesWholeSnapshotAndCancelDoesNotWrite()
    {
        var sim = new SimulatedArchiveReader(); var store = new Store(sim); await using (var controller = Controller(sim, [1001, 9999], false, store))
        { await controller.LoadAsync(); Assert.Null(controller.Snapshot); Assert.False(controller.CanApply); await controller.ApplyAsync(); }
        await using (var controller = Controller(sim, [1001], true, store)) { await controller.LoadAsync(); }
        Assert.Equal(0, store.Writes); Assert.Equal(2, (await sim.ReadAsync(1001, 1, default))!.Placements.Count);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1001)]
    public async Task InvalidOrDuplicateSelectionNeverCallsProvider(int id)
    {
        var store = new Store(new()); var service = Service(store);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(1, [1001, id], default)); Assert.Equal(0, store.Reads);
    }
    [Fact]
    public async Task ValidationBoundsChangesAndForbidsForeignDestinationsAndReadOutsideEndWork()
    {
        var store = new Store(new()); var service = Service(store);
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(new(1, [1001], [new(new(2, 11), true)]), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(new(1, [1001], [], false, true), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ApplyAsync(new(1, [1001], [new(new(1), true)], true), default));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ReadAsync(1, Enumerable.Range(1, 1001).ToArray(), default)); Assert.Equal(0, store.Writes);
    }
    [Fact]
    public async Task DeadlineAndPreCancellationObserveProviderAndNeverRetry()
    {
        var store = new Store(new()) { Wait = true }; var service = new WorkBatchService(store, NullLogger<WorkBatchService>.Instance, TimeSpan.FromMilliseconds(30));
        await Assert.ThrowsAsync<TimeoutException>(() => service.ApplyAsync(new(1, [1001], [], true), default)); Assert.True(store.Token.IsCancellationRequested);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ApplyAsync(new(1, [1001], [], true), new(true))); Assert.Equal(1, store.Writes);
    }
    [Fact]
    public async Task IncorrectSnapshotOrReceiptCannotBePublished()
    {
        var store = new Store(new()) { Snapshot = new([new(9999, "synthetic", 1, [])], []) };
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(store).ReadAsync(1, [1001], default));
        store.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously); store.Completion.SetResult(new(1, -1, 0));
        await Assert.ThrowsAsync<InvalidDataException>(() => Service(store).ApplyAsync(new(1, [1001], [], true), default));
    }
    private static WorkFolderChoice Choice(WorkBatchViewModel c, int? folder) => c.Folders.Single(x => x.Key.FolderId == folder);
    private static WorkBatchService Service(IWorkBatchStore s) => new(s, NullLogger<WorkBatchService>.Instance);
    private static WorkBatchViewModel Controller(SimulatedArchiveReader s, int[] ids, bool ending = false, IWorkBatchStore? store = null) =>
        new(1, ids, ending, Service(store ?? s), new(s, NullLogger<ArchiveBrowser>.Instance), new(s, NullLogger<FolderCreator>.Instance));
    private sealed class Store(SimulatedArchiveReader sim) : IWorkBatchStore
    {
        public Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token) => sim.ReplayBatchAsync(changes, token);
        internal int Reads, Writes; internal bool LoseResponse, Wait; internal CancellationToken Token; internal WorkBatchRequest? Request; internal WorkBatchSnapshot? Snapshot;
        internal TaskCompletionSource<WorkBatchReceipt?>? Completion; internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<WorkBatchSnapshot?> ReadBatchAsync(int employee, IReadOnlyList<int> ids, CancellationToken token)
        { Reads++; return Snapshot ?? await sim.ReadBatchAsync(employee, ids, token); }
        public async Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken token)
        {
            Writes++; Request = request; Token = token; Entered.TrySetResult(); if (Wait) await Task.Delay(Timeout.Infinite, token);
            if (Completion is not null) return await Completion.Task;
            var result = await sim.ApplyBatchAsync(request, token); if (LoseResponse) throw new DocumentWorkException("synthetic"); return result;
        }
    }
}
