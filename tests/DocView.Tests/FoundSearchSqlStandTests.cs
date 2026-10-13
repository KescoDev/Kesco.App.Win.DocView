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
    public async Task WorkCriteriaRetainCurrentOperatorAndRecheckSubstitutionVisibility()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        FoundCriteriaSearch Work(int document, int? employee) => new([new DocumentIdsCriterion([document]), new DocumentWorkCriterion(employee)], FoundSearchMode.Replace);
        Assert.Equal(1, (await store.SearchCriteriaAsync(Work(1, null), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(Work(139, 2), default))!.Count);
        await db.GrantAsync(0);
        Assert.Equal(1, (await store.SearchCriteriaAsync(Work(139, 2), default))!.Count);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.FoundOwner", """
            SELECT КодСотрудника
            FROM dbo.ДокументыНайденные
            WHERE КодДокумента = 139
            """, null, default)));
        Assert.Equal(0, (await store.SearchCriteriaAsync(Work(139, null), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(Work(140, 3), default))!.Count);
        await db.ResetGrantAsync();
        Assert.Equal(0, (await store.SearchCriteriaAsync(Work(139, 2), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(Work(1, int.MaxValue), default))!.Count);
    }

    [SqlStandFact]
    public async Task TypedDateAndIdQueriesPreserveBoundariesConjunctionAndVisibility()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = CASE КодДокумента WHEN 1 THEN CONVERT (datetime, '20261001', 112) WHEN 2 THEN CONVERT (datetime,
                '2026-10-01T23:59:59', 126) WHEN 3 THEN CONVERT (datetime, '20261002', 112)
            ELSE NULL
            END
            WHERE КодДокумента IN (1, 2, 3, 4);
            """);
        DocumentCriterion[] day = [new DocumentIdsCriterion([1,2,3,4,139,140]), new DocumentDateCriterion(new(2026,10,1), new(2026,10,2))];
        Assert.Equal(2, (await store.SearchCriteriaAsync(new(day, FoundSearchMode.Replace), default))!.Count);
        Assert.Equal([1,2], (await store.ReadAsync(new(), default)).Items.Select(x => x.DocumentId));
        Assert.Equal(3, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([4]), new DocumentDateCriterion(null,null)], FoundSearchMode.Add), default))!.Count);
        Assert.Equal(0, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,2],true)], FoundSearchMode.Intersect), default))!.Count);
        Assert.Equal(1, (await store.SearchCriteriaAsync(new([new DocumentIdsCriterion([1,1],true)], FoundSearchMode.Replace), default))!.Count);
        var visible = Assert.Single(await db.QueryAsync<int>("Test.VisibleCount", """
            SELECT COUNT (DISTINCT КодДокумента)
            FROM dbo.vwДокументы
            """, null, default));
        Assert.Equal(visible, (await store.SearchCriteriaAsync(new([], FoundSearchMode.Replace, true), default))!.Count);
    }

    [SqlStandFact]
    public async Task ThreeModesHonorVisibilityDeduplicationAndCurrentSid()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await db.ExecuteAsync("""
            DELETE dbo.ДокументыНайденные;
            INSERT dbo.vwДокументыНайденные (КодДокумента) VALUES (125);
            UPDATE dbo.ДокументыНайденные SET КодСотрудника = 2;
            """);
        Assert.Equal(2, (await store.SearchAsync(new([1, 2, 2, 139, 140, int.MaxValue], FoundSearchMode.Replace), default))!.Count);
        Assert.Equal(3, (await store.SearchAsync(new([2, 3], FoundSearchMode.Add), default))!.Count);
        Assert.Equal(2, (await store.SearchAsync(new([2, 3, 4], FoundSearchMode.Intersect), default))!.Count);
        var page = await store.ReadAsync(new(0, 1), default); Assert.Equal(2, Assert.Single(page.Items).DocumentId); Assert.True(page.HasMore);
        page = await store.ReadAsync(new(1, 1), default); Assert.Equal(3, Assert.Single(page.Items).DocumentId); Assert.False(page.HasMore);
        Assert.Equal(125, Assert.Single(await db.QueryAsync<int>("Test.OtherFound", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 2
            """, null, default)));
        Assert.Equal(0, (await store.SearchAsync(new([int.MaxValue], FoundSearchMode.Replace), default))!.Count);
    }

    [SqlStandFact]
    public async Task MissingCurrentSidDoesNotChangeExistingResults()
    {
        await using var db = await Fixture.CreateAsync(); var store = new SqlFoundSearchStore(db);
        await store.SearchAsync(new([125], FoundSearchMode.Replace), default);
        await db.ExecuteAsync("""
            UPDATE Инвентаризация.dbo.Сотрудники SET SID = NULL
            WHERE КодСотрудника = 1;
            """);
        Assert.Null(await store.SearchAsync(new([1], FoundSearchMode.Replace), default));
        Assert.Equal(125, Assert.Single(await db.QueryAsync<int>("Test.Preserved", """
            SELECT КодДокумента
            FROM dbo.ДокументыНайденные
            WHERE КодСотрудника = 1
            """, null, default)));
        Assert.Empty((await store.ReadAsync(new(), default)).Items);
    }

    [SqlStandFact]
    public async Task ActualExecutorRollsBackDeleteOnFailureAndCancellationBeforeInsert()
    {
        var db = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(db);
        Assert.Equal(0, Assert.Single(await db.QueryAsync<int>("Test.EmptyFound", """
            SELECT COUNT (*)
            FROM dbo.ДокументыНайденные
            """, null, default)));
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
            inner.WriteAsync<T>(name, sql.Replace("""
                IF @Mode IN (0, 2)
                """, interruption + """
                
                IF @Mode IN (0, 2)
                """), parameters, token, type);
    }
}
