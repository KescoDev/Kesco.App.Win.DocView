using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using static DocView.Tests.FolderCreateSqlStandTests;

namespace DocView.Tests;

/// <summary>Deletes only per-run synthetic folders/memberships. Original fixture documents, work rows and hierarchy must survive.</summary>
[Collection("SQL stand")]
public sealed class FolderDeleteSqlStandTests
{
    [SqlStandFact]
    public async Task DeletingCurrentSubtreeRemovesMembershipsRulesAndSharesButPreservesArchiveAndOtherWork()
    {
        var executor = Executor(); int owner = await Guard(executor); var writer = new SqlFolderWriter(executor);
        var treeBefore = await ReadTree(executor); var stateBefore = await State(executor);
        string marker = "DV-DELETE-" + Guid.NewGuid().ToString("N");
        try
        {
            var parent = (await writer.CreateAsync(new(owner), marker, default))!;
            var child = (await writer.CreateAsync(parent.Key, marker, default))!;
            var grandchild = (await writer.CreateAsync(child.Key, marker, default))!;
            foreach (var folder in new[] { parent, child, grandchild }) await AddMembership(executor, folder.Key);
            await executor.WriteAsync<int>("Test.DeleteDependents", """
                INSERT dbo.ПапкиДокументовОбщийДоступ (КодПапкиДокументов, КодСотрудника)
                SELECT @Id,
                КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Login = 'docview.test.reviewer';
                INSERT dbo.ПравилаПапкиДокументов (КодПапкиДокументов, Описание) VALUES (@Id, @Marker);
                SELECT 1;
                """, new { Id = child.Key.FolderId, Marker = marker }, default);
            int foreignId = treeBefore.Single(x => x.EmployeeId != owner).Id;
            var before = await ReadTree(executor);
            Assert.Null(await writer.DeleteAsync(new(owner), default));
            Assert.Null(await writer.DeleteAsync(new(owner + 1, parent.Key.FolderId), default));
            Assert.Null(await writer.DeleteAsync(new(owner, foreignId), default));
            Assert.Null(await writer.DeleteAsync(new(owner, int.MaxValue), default));
            Assert.Equal(before, await ReadTree(executor));
            var result = await writer.DeleteAsync(parent.Key, default);
            Assert.NotNull(result); Assert.Equal(new WorkFolderKey(owner), result.Parent);
            Assert.Equal(3, result.DeletedFolders); Assert.Equal(3, result.RemovedWorkItems);
            Assert.Equal(treeBefore, await ReadTree(executor)); Assert.Equal(stateBefore, await State(executor));
            Assert.Null(await writer.DeleteAsync(parent.Key, default));
        }
        finally { await CleanupDeletionFixture(executor, owner, marker); }
    }

    [SqlStandFact]
    public async Task ErrorCancellationAndTimeoutAfterDeletionRollBackWholeSubtreeAndMemberships()
    {
        var executor = Executor(); int owner = await Guard(executor); var writer = new SqlFolderWriter(executor);
        string marker = "DV-DELETE-" + Guid.NewGuid().ToString("N");
        try
        {
            var parent = (await writer.CreateAsync(new(owner), marker, default))!;
            var child = (await writer.CreateAsync(parent.Key, marker, default))!; await AddMembership(executor, child.Key);
            var before = await ReadTree(executor); var stateBefore = await State(executor);
            var failing = new SqlFolderWriter(new AfterDeleteExecutor(executor, "RAISERROR('Synthetic post-delete failure',16,1);"));
            await Assert.ThrowsAsync<FolderWriteException>(() => failing.DeleteAsync(parent.Key, default));
            Assert.Equal(before, await ReadTree(executor)); Assert.Equal(stateBefore, await State(executor));
            var delayed = new SqlFolderWriter(new AfterDeleteExecutor(executor, "WAITFOR DELAY '00:00:05';"));
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => delayed.DeleteAsync(parent.Key, cancel.Token));
            Assert.Equal(before, await ReadTree(executor)); Assert.Equal(stateBefore, await State(executor));
            var timeout = new SqlFolderWriter(new AfterDeleteExecutor(Executor(1), "WAITFOR DELAY '00:00:05';"));
            await Assert.ThrowsAsync<FolderWriteException>(() => timeout.DeleteAsync(parent.Key, default));
            Assert.Equal(before, await ReadTree(executor)); Assert.Equal(stateBefore, await State(executor));
            var success = await writer.DeleteAsync(child.Key, default);
            Assert.Equal(parent.Key, success!.Parent); Assert.Equal(1, success.DeletedFolders); Assert.Equal(1, success.RemovedWorkItems);
        }
        finally { await CleanupDeletionFixture(executor, owner, marker); }
    }

    private static async Task AddMembership(SqlDatabaseExecutor executor, WorkFolderKey folder) =>
        await executor.WriteAsync<int>("Test.DeleteMembership", """
            INSERT dbo.vwДокументыВРаботе (КодДокумента, КодПапкиДокументов)
            SELECT КодДокумента,
            @Id
            FROM dbo.Документы
            WHERE НомерДокумента = N'DV-TEST-125'
            AND Описание LIKE N'DOCVIEW-TEST-v1:%';
            SELECT 1;
            """, new { Id = folder.FolderId }, default);

    private static async Task<StateRow> State(SqlDatabaseExecutor executor) => Assert.Single(await executor.QueryAsync<StateRow>("Test.DeleteState", """
        SELECT (
            SELECT COUNT (*)
            FROM dbo.Документы) AS Documents,
        (
            SELECT COUNT (*)
            FROM dbo.ИзображенияДокументов) AS Images,
        (
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе) AS WorkItems,
        (
            SELECT COUNT (*)
            FROM dbo.ПапкиДокументовОбщийДоступ) AS Shares,
        (
            SELECT COUNT (*)
            FROM dbo.ПравилаПапкиДокументов) AS Rules;
        """, null, default));

    private static async Task CleanupDeletionFixture(SqlDatabaseExecutor executor, int owner, string marker)
    {
        await Guard(executor);
        await executor.WriteAsync<int>("Test.DeleteCleanupMemberships", """
            DELETE dbo.vwДокументыВРаботе
            WHERE КодПапкиДокументов IN (
                SELECT КодПапкиДокументов
                FROM dbo.vwПапкиДокументов
                WHERE КодСотрудника = @Owner
                AND ПапкаДокументов = @Marker);
            SELECT 1;
            """, new { Owner = owner, Marker = marker }, default);
        await Cleanup(executor, owner, marker);
    }

    private sealed record StateRow(int Documents, int Images, int WorkItems, int Shares, int Rules);

    /// <summary>Injects a failure/wait after all real delete statements, before the executor can commit; never changes stored objects.</summary>
    private sealed class AfterDeleteExecutor(ITransactionalDatabaseExecutor inner, string suffix) : ITransactionalDatabaseExecutor
    {
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
            => inner.QueryAsync<T>(name, sql, parameters, token, commandType);
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
            => inner.WriteAsync<T>(name, sql + "\n" + suffix, parameters, token, commandType);
    }
}
