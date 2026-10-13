using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using static DocView.Tests.FolderCreateSqlStandTests;

namespace DocView.Tests;

/// <summary>Real hierarchy moves on per-run synthetic folders only; checks existing trigger contracts without altering schema.</summary>
[Collection("SQL stand")]
public sealed class FolderMoveSqlStandTests
{
    [SqlStandFact]
    public async Task MovesBothWaysPreserveDescendantsMembershipsAndExistingTriggerOrderSemantics()
    {
        var db = Executor(); int owner = await Guard(db); var writer = new SqlFolderWriter(db);
        var original = await ReadTree(db); string marker = "DV-MOVE-" + Guid.NewGuid().ToString("N");
        try
        {
            var a = (await writer.CreateAsync(new(owner), marker, default))!;
            var child = (await writer.CreateAsync(a.Key, marker, default))!;
            var grandchild = (await writer.CreateAsync(child.Key, marker, default))!;
            var b = (await writer.CreateAsync(new(owner), marker, default))!;
            var c = (await writer.CreateAsync(new(owner), marker, default))!;
            await db.WriteAsync<int>("Test.MoveMembership", """
                INSERT dbo.vwДокументыВРаботе (КодДокумента, КодПапкиДокументов)
                SELECT КодДокумента,
                @Id
                FROM dbo.Документы
                WHERE НомерДокумента = N'DV-TEST-125';
                INSERT dbo.ПапкиДокументовОбщийДоступ (КодПапкиДокументов, КодСотрудника)
                SELECT @Id,
                КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Login = 'docview.test.reviewer';
                INSERT dbo.ПравилаПапкиДокументов (КодПапкиДокументов, Описание) VALUES (@Id, @Marker);
                SELECT 1;
                """, new { Id = child.Key.FolderId, Marker = marker }, default);
            var dependents = await Dependents(db, child.Key.FolderId!.Value);
            var beforeReject = await ReadTree(db);
            int foreign = original.Single(x => x.EmployeeId != owner).Id;
            foreach (var invalid in new[] {
                new FolderMove(new(owner), b.Key, FolderMoveKind.Into), new(a.Key,a.Key,FolderMoveKind.Into),
                new(a.Key,grandchild.Key,FolderMoveKind.Into), new(a.Key,child.Key,FolderMoveKind.Before),
                new(a.Key,new(owner),FolderMoveKind.Before), new(a.Key,new(owner,foreign),FolderMoveKind.Into),
                new(new(owner,foreign),a.Key,FolderMoveKind.Into), new(a.Key,new(owner,int.MaxValue),FolderMoveKind.Into),
                new(new(owner+1,a.Key.FolderId),new(owner+1,b.Key.FolderId),FolderMoveKind.Into) })
                Assert.Null(await writer.MoveAsync(invalid, default));
            Assert.Equal(beforeReject, await ReadTree(db));

            // Toward larger L: whole source subtree becomes the last child of B.
            Assert.Equal(b.Key.FolderId, (await writer.MoveAsync(new(a.Key,b.Key,FolderMoveKind.Into),default))!.ParentId);
            var tree = await ReadTree(db); ValidateTree(tree);
            Assert.Equal(a.Key.FolderId, tree.Single(x => x.Id == child.Key.FolderId).ParentId);
            Assert.Equal(child.Key.FolderId, tree.Single(x => x.Id == grandchild.Key.FolderId).ParentId);
            Assert.Equal(dependents, await Dependents(db, child.Key.FolderId.Value));
            var noOp = await writer.MoveAsync(new(a.Key,b.Key,FolderMoveKind.Into), default);
            Assert.NotNull(noOp); Assert.Equal(tree, await ReadTree(db));

            // Before an ancestor: source leaves B, moves left, and sits immediately before B.
            Assert.Null((await writer.MoveAsync(new(a.Key,b.Key,FolderMoveKind.Before),default))!.ParentId);
            tree = await ReadTree(db); ValidateTree(tree);
            Assert.Equal(tree.Single(x=>x.Id==a.Key.FolderId).R+1, tree.Single(x=>x.Id==b.Key.FolderId).L);
            // Root-to-root Into is NOT a no-op in this trigger: NULL comparison falls through and appends globally.
            await writer.MoveAsync(new(a.Key,new(owner),FolderMoveKind.Into),default);
            tree = await ReadTree(db); ValidateTree(tree);
            Assert.True(tree.Single(x=>x.Id==a.Key.FolderId).L > tree.Single(x=>x.Id==c.Key.FolderId).R);
            await writer.MoveAsync(new(c.Key,a.Key,FolderMoveKind.Before),default);
            tree = await ReadTree(db); ValidateTree(tree);
            Assert.Equal(tree.Single(x=>x.Id==c.Key.FolderId).R+1,tree.Single(x=>x.Id==a.Key.FolderId).L);
            Assert.Equal(dependents, await Dependents(db, child.Key.FolderId.Value));
            Assert.All(tree.Where(x=>x.Name==marker), x=>Assert.Equal(owner,x.EditorId));
        }
        finally { await CleanupMove(db, owner, marker); }
        Assert.Equal(original, await ReadTree(db));
    }

    [SqlStandFact]
    public async Task ErrorCancellationAndTimeoutAfterRealMoveRollBackHierarchy()
    {
        var db = Executor(); int owner = await Guard(db); var writer = new SqlFolderWriter(db);
        string marker = "DV-MOVE-" + Guid.NewGuid().ToString("N"); var original = await ReadTree(db);
        try
        {
            var a = (await writer.CreateAsync(new(owner), marker, default))!;
            await writer.CreateAsync(a.Key, marker, default);
            var b = (await writer.CreateAsync(new(owner), marker, default))!;
            var before = await ReadTree(db); var move = new FolderMove(a.Key,b.Key,FolderMoveKind.Into);
            var failing = new SqlFolderWriter(new AfterMoveExecutor(db,"RAISERROR('Synthetic post-move failure',16,1);"));
            await Assert.ThrowsAsync<FolderWriteException>(()=>failing.MoveAsync(move,default));
            Assert.Equal(before,await ReadTree(db));
            var delayed = new SqlFolderWriter(new AfterMoveExecutor(db,"WAITFOR DELAY '00:00:05';"));
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(()=>delayed.MoveAsync(move,cancel.Token));
            Assert.Equal(before,await ReadTree(db));
            var timeout = new SqlFolderWriter(new AfterMoveExecutor(Executor(1),"WAITFOR DELAY '00:00:05';"));
            await Assert.ThrowsAsync<FolderWriteException>(()=>timeout.MoveAsync(move,default));
            Assert.Equal(before,await ReadTree(db));
        }
        finally { await CleanupMove(db,owner,marker); }
        Assert.Equal(original,await ReadTree(db));
    }

    [SqlStandFact]
    public async Task OpposingConcurrentMovesCannotCreateCycleAndConcurrentCreateKeepsNestedSet()
    {
        var db = Executor(); int owner = await Guard(db); var writer = new SqlFolderWriter(db);
        string marker = "DV-MOVE-" + Guid.NewGuid().ToString("N"); var original = await ReadTree(db);
        try
        {
            var a = (await writer.CreateAsync(new(owner),marker,default))!;
            var b = (await writer.CreateAsync(new(owner),marker,default))!;
            var moves = await Task.WhenAll(writer.MoveAsync(new(a.Key,b.Key,FolderMoveKind.Into),default),
                writer.MoveAsync(new(b.Key,a.Key,FolderMoveKind.Into),default));
            Assert.Single(moves, x=>x is not null); ValidateTree(await ReadTree(db));
            var child = moves.Single(x=>x is not null)!;
            await Task.WhenAll(writer.MoveAsync(new(child.Key,new(owner),FolderMoveKind.Into),default),
                writer.CreateAsync(child.Key,marker,default));
            ValidateTree(await ReadTree(db));
        }
        finally { await CleanupMove(db,owner,marker); }
        Assert.Equal(original,await ReadTree(db));
    }

    private static void ValidateTree(IReadOnlyList<TreeRow> tree)
    {
        Assert.Equal(Enumerable.Range(1,tree.Count*2),tree.SelectMany(x=>new[]{x.L,x.R}).Order());
        foreach(var row in tree)
        {
            Assert.True(row.L<row.R);
            if(row.ParentId is int id)
            { var parent=tree.Single(x=>x.Id==id); Assert.True(parent.L<row.L && parent.R>row.R); Assert.Equal(parent.EmployeeId,row.EmployeeId); }
            Assert.Equal((row.R-row.L-1)/2,tree.Count(x=>x.L>row.L && x.R<row.R));
        }
    }
    private static Task<IReadOnlyList<string>> Dependents(SqlDatabaseExecutor db,int id) => db.QueryAsync<string>("Test.MoveDependents","""
        SELECT 'W:' + CONVERT (varchar, КодДокумента) + ':' + CONVERT (varchar, КодПапкиДокументов) AS Value
        FROM dbo.ДокументыВРаботе
        WHERE КодПапкиДокументов = @Id
        UNION ALL
        SELECT 'S:' + CONVERT (varchar, КодСотрудника) + ':' + CONVERT (varchar, КодПапкиДокументов)
        FROM dbo.ПапкиДокументовОбщийДоступ
        WHERE КодПапкиДокументов = @Id
        UNION ALL
        SELECT 'R:' + CONVERT (varchar, КодПравилаПапкиДокументов) + ':' + CONVERT (varchar, КодПапкиДокументов)
        FROM dbo.ПравилаПапкиДокументов
        WHERE КодПапкиДокументов = @Id
        ORDER BY Value;
        """,new{Id=id},default);
    private static async Task CleanupMove(SqlDatabaseExecutor db,int owner,string marker)
    {
        await Guard(db);
        await db.WriteAsync<int>("Test.MoveCleanup","""
            DELETE dbo.vwДокументыВРаботе
            WHERE КодПапкиДокументов IN (
                SELECT КодПапкиДокументов
                FROM dbo.vwПапкиДокументов
                WHERE КодСотрудника = @Owner
                AND ПапкаДокументов = @Marker);
            SELECT 1;
            """,new{Owner=owner,Marker=marker},default);
        await Cleanup(db,owner,marker);
    }
    /// <summary>Fails or waits after the real provider batch, before commit; stored database objects remain unchanged.</summary>
    private sealed class AfterMoveExecutor(ITransactionalDatabaseExecutor inner,string suffix) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)
            =>inner.QueryAsync<T>(name,sql,parameters,token,type);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name,string sql,object? parameters,CancellationToken token,CommandType type=CommandType.Text)
            =>inner.WriteAsync<T>(name,sql+"\n"+suffix,parameters,token,type);
    }
}
