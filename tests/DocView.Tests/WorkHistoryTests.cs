using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class WorkHistoryTests
{
    [Fact]
    public async Task AddedRootUndoRedoPreservesOtherFoldersAndDuplicateUsesLegacyTuple()
    {
        var sim=new SimulatedArchiveReader();var history=new WorkHistory(Service(sim));
        var duplicate=(await sim.AddAsync(1001,new(1),default))!;Assert.False(duplicate.Created);history.RecordAdded(duplicate);
        Assert.Equal(1,await history.ReplayAsync(false,1,default));
        Assert.Equal(new(1,10),Assert.Single((await sim.ReadAsync(1001,1,default))!.Placements).Folder);
        Assert.Equal(1,await history.ReplayAsync(true,1,default));Assert.Equal(2,(await sim.ReadAsync(1001,1,default))!.Placements.Count);
        Assert.Single(history.Undo);Assert.Empty(history.Redo);
    }
    [Fact]
    public async Task MixedGroupHistoryOnlyFirstDocumentEvenIfAlreadyPresent()
    {
        var sim=new SimulatedArchiveReader();await sim.AddAsync(1001,new(1,11),default);
        var request=new WorkBatchRequest(1,[1001,1002],[new(new(1,11),true)]);await Service(sim).ApplyAsync(request,default);
        var history=new WorkHistory(Service(sim));history.RecordBatch(request,new(1));
        Assert.Equal(1001,Assert.Single(history.Undo).DocumentId);await history.ReplayAsync(false,1,default);
        Assert.DoesNotContain((await sim.ReadAsync(1001,1,default))!.Placements,x=>x.Folder.FolderId==11);
        Assert.Contains((await sim.ReadAsync(1002,1,default))!.Placements,x=>x.Folder.FolderId==11);
        await history.ReplayAsync(true,1,default);Assert.Contains((await sim.ReadAsync(1001,1,default))!.Placements,x=>x.Folder.FolderId==11);
    }
    [Fact]
    public async Task EndWorkRestoresOnlySourceInLifoOrderAndNeverUnreadMessages()
    {
        var sim=new SimulatedArchiveReader();var service=Service(sim);var history=new WorkHistory(service);
        var request=new WorkBatchRequest(1,[1001,1002],[],true,true);await service.ApplyAsync(request,default);history.RecordBatch(request,new(1,10));
        Assert.Equal(new[]{1002,1001},history.Undo.Select(x=>x.DocumentId));
        await history.ReplayAsync(false,2,default);
        var state=(await service.ReadAsync(1,[1001,1002],default))!;Assert.All(state.Documents,x=>Assert.Equal(new(1,10),Assert.Single(x.Placements).Folder));
        Assert.Empty(state.UnreadDocumentIds);
        await history.ReplayAsync(true,2,default);Assert.All((await service.ReadAsync(1,[1001,1002],default))!.Documents,x=>Assert.Empty(x.Placements));
    }
    [Fact]
    public async Task RemovalHasNoHistoryAndNewAdditionClearsRedoWithFiftyEntryBound()
    {
        var sim=new SimulatedArchiveReader();var history=new WorkHistory(Service(sim));history.RecordAdded(new(1001,new(1,new(1)),false));
        await history.ReplayAsync(false,1,default);
        history.RecordBatch(new(1,[1002],[new(new(1,10),false)]),new(1));Assert.Single(history.Redo);Assert.Empty(history.Undo);
        for(int id=1001;id<=1055;id++)history.RecordAdded(new(id,new(id-1000,new(1)),false));
        Assert.Equal(50,history.Undo.Count);Assert.Equal(1006,history.Undo[^1].DocumentId);Assert.Empty(history.Redo);
        history.Clear();Assert.Empty(history.Undo);
    }
    [Fact]
    public async Task MissingDestinationStopsMultiUndoWithoutPoppingFailedEntry()
    {
        var sim=new SimulatedArchiveReader();var history=new WorkHistory(Service(sim));
        history.RecordBatch(new(1,[1001],[],true),new(1,11));history.RecordAdded(new(1002,new(2,new(1)),false));
        await sim.DeleteAsync(new(1,11),default);
        Assert.Equal(1,await history.ReplayAsync(false,2,default));Assert.Equal(1001,Assert.Single(history.Undo).DocumentId);Assert.Single(history.Redo);
    }
    [Fact]
    public async Task EventQueueCoalescesRepeatedCommandsAndDrainsLateConfirmedResult()
    {
        var store=new Store(){Completion=new(TaskCreationOptions.RunContinuationsAsynchronously)};var policy=new WorkHistory(Service(store));
        policy.RecordAdded(new(1001,new(1,new(1)),false));var controller=new WorkHistoryController(policy);
        var first=controller.ReplayAsync(false);Assert.Same(first,controller.ReplayAsync(false));
        await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));var close=controller.DisposeAsync().AsTask();Assert.False(close.IsCompleted);
        Assert.True(store.Token.IsCancellationRequested);store.Completion.SetResult(new(0,1,0));await first;await close;
        Assert.Equal(1,store.Writes);Assert.Single(controller.Redo);Assert.Empty(controller.Undo);
    }
    [Fact]
    public async Task UncertainResponseBlocksReplayAndClearNeverTouchesData()
    {
        var store=new Store(){Fail=true};await using var controller=new WorkHistoryController(new WorkHistory(Service(store)));
        controller.RecordAdded(new(1001,new(1,new(1)),false));await controller.ReplayAsync(false);
        Assert.True(controller.IsUncertain);Assert.False(controller.CanUndo);Assert.Single(controller.Undo);
        await controller.ReplayAsync(false);Assert.Equal(1,store.Writes);controller.Clear();Assert.False(controller.IsUncertain);Assert.Empty(controller.Undo);Assert.Equal(1,store.Writes);
    }
    [Fact]
    public async Task ConfirmedSingleAndBatchControllersRegisterOriginalContext()
    {
        var sim=new SimulatedArchiveReader();await using var history=new WorkHistoryController(new WorkHistory(Service(sim)));
        var browser=new ArchiveBrowser(sim,NullLogger<ArchiveBrowser>.Instance);var creator=new FolderCreator(sim,NullLogger<FolderCreator>.Instance);
        await using(var add=new DocumentWorkController(1,new(sim,NullLogger<DocumentWorkService>.Instance),browser,creator,history))
        {await add.LoadAsync("2001");await add.AddAsync(new(1,11));Assert.Equal(2001,Assert.Single(history.Undo).DocumentId);}
        await using(var end=new WorkBatchController(1,[2001],true,Service(sim),browser,creator,history,new(1,11)))
        {await end.LoadAsync();await end.ApplyAsync();}
        var entry=Assert.IsType<WorkHistoryEntry>(history.Undo[0]);Assert.False(entry.WasAddition);Assert.Equal(new(1,11),entry.Folder);
        await history.ReplayAsync(false);Assert.Equal(new(1,11),Assert.Single((await sim.ReadAsync(2001,1,default))!.Placements).Folder);
    }
    [Theory][InlineData(0)][InlineData(51)]
    public async Task InvalidReplayCountsNeverWrite(int count)
    {
        var store=new Store();var history=new WorkHistory(Service(store));history.RecordAdded(new(1001,new(1,new(1)),false));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(()=>history.ReplayAsync(false,count,default));Assert.Equal(0,store.Writes);
    }
    private static WorkBatchService Service(IWorkBatchStore store)=>new(store,NullLogger<WorkBatchService>.Instance);
    private sealed class Store:IWorkBatchStore
    {
        internal bool Fail;internal int Writes;internal CancellationToken Token;internal TaskCompletionSource<WorkBatchReceipt?>? Completion;
        internal readonly TaskCompletionSource Entered=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<WorkBatchSnapshot?> ReadBatchAsync(int e,IReadOnlyList<int> ids,CancellationToken ct)=>Task.FromResult<WorkBatchSnapshot?>(null);
        public async Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request,CancellationToken ct)
        {Writes++;Token=ct;Entered.TrySetResult();if(Fail)throw new DocumentWorkException("synthetic");return Completion is null ? new(0,1,0) : await Completion.Task;}
    }
}
