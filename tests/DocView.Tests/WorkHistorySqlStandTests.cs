using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using static DocView.Tests.WorkBatchSqlStandTests;

namespace DocView.Tests;

/// <summary>Tests approved whole-action replay against real transactions/procedures using isolated per-run fixtures.</summary>
[Collection("SQL stand")]
public sealed class WorkHistorySqlStandTests
{
    [SqlStandFact]
    public async Task EndWorkUndoAllPlacementsRedoWholeActionPreservesMessageRead()
    {
        await using var f = await Fixture.Create(); await f.SeedMessages();
        var store = new SqlWorkBatchStore(f.Commands); var service = new WorkBatchService(store, NullLogger<WorkBatchService>.Instance); var history = new WorkHistory(service);
        var ids = f.Ids.Take(2).ToArray(); await service.ApplyAsync(new(f.Owner, ids, [new(new(f.Owner), true), new(f.Folder, true)]), default);
        var end = new WorkBatchRequest(f.Owner, ids, [], true, true); history.RecordBatch((await service.ApplyAsync(end, default))!);
        var messages = await f.MessageRows(); Assert.Equal(2, messages.Count(x => x.ReadAt.HasValue));
        Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Equal(new[] { new WorkFolderKey(f.Owner), f.Folder }, x.Placements.Select(p => p.Folder)));
        Assert.Equal(1, await history.ReplayAsync(true, 1, default));
        Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Empty(x.Placements)); Assert.Equal(messages, await f.MessageRows());
    }
    [SqlStandFact]
    public async Task MixedReplayAndPostWriteFailurePreserveExistingMembershipAndStack()
    {
        await using var f = await Fixture.Create(); var store = new SqlWorkBatchStore(f.Commands); var service = new WorkBatchService(store, NullLogger<WorkBatchService>.Instance);
        var ids = f.Ids.Take(2).ToArray(); await service.ApplyAsync(new(f.Owner, [ids[0]], [new(f.Folder, true)]), default);
        var request = new WorkBatchRequest(f.Owner, ids, [new(f.Folder, true)]); var receipt = (await service.ApplyAsync(request, default))!;
        Assert.Equal(ids[1], Assert.Single(receipt.Changes).DocumentId);
        var broken = new WorkHistory(new(new SqlWorkBatchStore(new AfterWrite(f.Commands)), NullLogger<WorkBatchService>.Instance)); broken.RecordBatch(receipt);
        await Assert.ThrowsAsync<DocumentWorkException>(() => broken.ReplayAsync(false, 1, default)); Assert.Single(broken.Undo); Assert.Empty(broken.Redo);
        Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Single(x.Placements));
        var history = new WorkHistory(service); history.RecordBatch(receipt); await history.ReplayAsync(false, 1, default);
        var state = (await service.ReadAsync(f.Owner, ids, default))!; Assert.Single(state.Documents[0].Placements); Assert.Empty(state.Documents[1].Placements);
        await history.ReplayAsync(true, 1, default); Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Single(x.Placements));
    }
    [SqlStandFact]
    public async Task WholeRemovalRestoresAllDocumentsAndPostWriteFailureRollsBackEveryPair()
    {
        await using var f = await Fixture.Create(); var service = new WorkBatchService(new SqlWorkBatchStore(f.Commands), NullLogger<WorkBatchService>.Instance);
        var ids = f.Ids.ToArray(); await service.ApplyAsync(new(f.Owner, ids, [new(f.Folder, true), new(new(f.Owner), true)]), default);
        var receipt = (await service.ApplyAsync(new(f.Owner, ids, [new(f.Folder, false)]), default))!;
        Assert.Equal(3, receipt.Changes.Count);
        var broken = new WorkHistory(new(new SqlWorkBatchStore(new AfterWrite(f.Commands)), NullLogger<WorkBatchService>.Instance)); broken.RecordBatch(receipt);
        await Assert.ThrowsAsync<DocumentWorkException>(() => broken.ReplayAsync(false, 1, default));
        Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Equal(new(f.Owner), Assert.Single(x.Placements).Folder));
        var history = new WorkHistory(service); history.RecordBatch(receipt); await history.ReplayAsync(false, 1, default);
        Assert.All((await service.ReadAsync(f.Owner, ids, default))!.Documents, x => Assert.Equal(2, x.Placements.Count));
    }
    private sealed class AfterWrite(ITransactionalDatabaseExecutor inner) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string n, string sql, object? p, CancellationToken ct, CommandType type = CommandType.Text) => inner.QueryAsync<T>(n, sql, p, ct, type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string n, string sql, object? p, CancellationToken ct, CommandType type = CommandType.Text) => inner.WriteAsync<T>(n, sql + "\nRAISERROR('Synthetic history failure',16,1);", p, ct, type);
    }
}
