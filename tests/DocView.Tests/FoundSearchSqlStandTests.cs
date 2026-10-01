using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Real legacy found views/trigger plus production-executor rollback; synthetic stand only, no DDL.</summary>
[Collection("SQL stand")]
public sealed class FoundSearchSqlStandTests
{
    [SqlStandFact]
    public async Task ThreeModesHonorVisibilityDeduplicationAndCurrentSid()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await db.ExecuteAsync("DELETE dbo.ДокументыНайденные; INSERT dbo.vwДокументыНайденные(КодДокумента) VALUES(125); UPDATE dbo.ДокументыНайденные SET КодСотрудника=2;");
        Assert.Equal(2, (await store.SearchAsync(new([1, 2, 2, 139, 140, int.MaxValue], FoundSearchMode.Replace), default))!.Count);
        Assert.Equal(3, (await store.SearchAsync(new([2, 3], FoundSearchMode.Add), default))!.Count);
        Assert.Equal(2, (await store.SearchAsync(new([2, 3, 4], FoundSearchMode.Intersect), default))!.Count);
        var page = await store.ReadAsync(new(0, 1), default); Assert.Equal(2, Assert.Single(page.Items).DocumentId); Assert.True(page.HasMore);
        page = await store.ReadAsync(new(1, 1), default); Assert.Equal(3, Assert.Single(page.Items).DocumentId); Assert.False(page.HasMore);
        Assert.Equal(125, Assert.Single(await db.QueryAsync<int>("Test.OtherFound", "SELECT КодДокумента FROM dbo.ДокументыНайденные WHERE КодСотрудника=2", null, default)));
        Assert.Equal(0, (await store.SearchAsync(new([int.MaxValue], FoundSearchMode.Replace), default))!.Count);
    }

    [SqlStandFact]
    public async Task MissingCurrentSidDoesNotChangeExistingResults()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await store.SearchAsync(new([125], FoundSearchMode.Replace), default);
        await db.ExecuteAsync("UPDATE Инвентаризация.dbo.Сотрудники SET SID=NULL WHERE КодСотрудника=1;");
        Assert.Null(await store.SearchAsync(new([1], FoundSearchMode.Replace), default));
        Assert.Equal(125, Assert.Single(await db.QueryAsync<int>("Test.Preserved", "SELECT КодДокумента FROM dbo.ДокументыНайденные WHERE КодСотрудника=1", null, default)));
        Assert.Empty((await store.ReadAsync(new(), default)).Items);
    }

    [SqlStandFact]
    public async Task ActualExecutorRollsBackDeleteOnFailureAndCancellationBeforeInsert()
    {
        var db = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(db);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.EmptyFound", "SELECT COUNT(*) FROM dbo.ДокументыНайденные", null, default)));
        var store = new SqlFoundSearchStore(db);
        try
        {
            await store.SearchAsync(new([125], FoundSearchMode.Replace), default);
            var failing = new SqlFoundSearchStore(new InterruptedWrite(db, "RAISERROR('Synthetic found failure',16,1); RETURN;"));
            var error = await Assert.ThrowsAsync<FoundSearchException>(() => failing.SearchAsync(new([1], FoundSearchMode.Replace), default));
            Assert.False(error.CommitOutcomeUnknown);
            Assert.Equal(125, Assert.Single((await store.ReadAsync(new(), default)).Items).DocumentId);
            var waiting = new SqlFoundSearchStore(new InterruptedWrite(db, "WAITFOR DELAY '00:00:10';"));
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.SearchAsync(new([2], FoundSearchMode.Replace), cancel.Token));
            Assert.Equal(125, Assert.Single((await store.ReadAsync(new(), default)).Items).DocumentId);
        }
        finally { await store.SearchAsync(new([int.MaxValue], FoundSearchMode.Replace), default); }
    }

    private sealed class InterruptedWrite(ITransactionalDatabaseExecutor inner, string interruption) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => inner.QueryAsync<T>(name, sql, parameters, token, type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) =>
            inner.WriteAsync<T>(name, sql.Replace("IF @Mode IN (0,2)", interruption + "\nIF @Mode IN (0,2)"), parameters, token, type);
    }
}
