using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.WorkBatchSqlStandTests;

namespace DocView.Tests;

/// <summary>Tests legacy replay against real transactions/procedures using B04.02's isolated per-run fixtures.</summary>
[Collection("SQL stand")]
public sealed class WorkHistorySqlStandTests
{
    [SqlStandFact]
    public async Task EndWorkUndoOnlySourceRedoPreservesOtherPlacementAndMessageRead()
    {
        await using var f=await Fixture.Create();await f.SeedMessages();
        var store=new SqlWorkBatchStore(f.Db);var service=new WorkBatchService(store,NullLogger<WorkBatchService>.Instance);var history=new WorkHistory(service);
        var ids=f.Ids.Take(2).ToArray();await service.ApplyAsync(new(f.Owner,ids,[new(new(f.Owner),true),new(f.Folder,true)]),default);
        var end=new WorkBatchRequest(f.Owner,ids,[],true,true);await service.ApplyAsync(end,default);history.RecordBatch(end,f.Folder);
        var messages=await f.MessageRows();Assert.Equal(2,messages.Count(x=>x.ReadAt.HasValue));
        Assert.Equal(2,await history.ReplayAsync(false,2,default));
        Assert.All((await service.ReadAsync(f.Owner,ids,default))!.Documents,x=>Assert.Equal(f.Folder,Assert.Single(x.Placements).Folder));
        await service.ApplyAsync(new(f.Owner,[ids[0]],[new(new(f.Owner),true)]),default);
        Assert.Equal(2,await history.ReplayAsync(true,2,default));
        var remaining=(await service.ReadAsync(f.Owner,ids,default))!;Assert.Equal(new(f.Owner),Assert.Single(remaining.Documents[0].Placements).Folder);
        Assert.Empty(remaining.Documents[1].Placements);Assert.Equal(messages,await f.MessageRows());
    }
    [SqlStandFact]
    public async Task MixedFirstDocumentReplayAndPostWriteFailureKeepLegacyScopeAndStack()
    {
        await using var f=await Fixture.Create();var store=new SqlWorkBatchStore(f.Db);var service=new WorkBatchService(store,NullLogger<WorkBatchService>.Instance);
        var ids=f.Ids.Take(2).ToArray();await service.ApplyAsync(new(f.Owner,[ids[0]],[new(f.Folder,true)]),default);
        var request=new WorkBatchRequest(f.Owner,ids,[new(f.Folder,true)]);await service.ApplyAsync(request,default);
        var broken=new WorkHistory(new(new SqlWorkBatchStore(new AfterWrite(f.Db)),NullLogger<WorkBatchService>.Instance));broken.RecordBatch(request,new(f.Owner));
        await Assert.ThrowsAsync<DocumentWorkException>(()=>broken.ReplayAsync(false,1,default));Assert.Single(broken.Undo);Assert.Empty(broken.Redo);
        Assert.All((await service.ReadAsync(f.Owner,ids,default))!.Documents,x=>Assert.Single(x.Placements));
        var history=new WorkHistory(service);history.RecordBatch(request,new(f.Owner));await history.ReplayAsync(false,1,default);
        var state=(await service.ReadAsync(f.Owner,ids,default))!;Assert.Empty(state.Documents[0].Placements);Assert.Single(state.Documents[1].Placements);
        await history.ReplayAsync(true,1,default);Assert.All((await service.ReadAsync(f.Owner,ids,default))!.Documents,x=>Assert.Single(x.Placements));
    }
    private sealed class AfterWrite(ITransactionalDatabaseExecutor inner):ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string n,string sql,object? p,CancellationToken ct,CommandType type=CommandType.Text)=>inner.QueryAsync<T>(n,sql,p,ct,type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string n,string sql,object? p,CancellationToken ct,CommandType type=CommandType.Text)=>inner.WriteAsync<T>(n,sql+"\nRAISERROR('Synthetic history failure',16,1);",p,ct,type);
    }
}
