using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Opt-in DML tests on the synthetic empty folder only; always restore its name and never change schema.</summary>
[Collection("SQL stand")]
public sealed class FolderSqlStandTests
{
    private static SqlDatabaseExecutor Executor(int timeout = 25) => new(
        "Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.FolderTests",
        NullLogger<SqlDatabaseExecutor>.Instance, timeout);

    [SqlStandFact]
    public async Task OwnRenamePreservesHierarchyAndRowsWhileForgedOwnerAndForeignFolderAreDenied()
    {
        var executor = Executor(); var original = await GuardedFolder(executor);
        var writer = new SqlFolderWriter(executor); var key = new WorkFolderKey(original.EmployeeId, original.Id);
        try
        {
            string name = "Тест 'параметра' ; --";
            var result = await writer.RenameAsync(key, name, default);
            Assert.NotNull(result); Assert.Equal(name, result.Name);
            var after = Assert.Single(await executor.QueryAsync<FolderState>("Test.FolderState", StateSql,
                new { FolderId = original.Id }, default));
            Assert.Equal(original.ParentId, after.ParentId); Assert.Equal(original.L, after.L); Assert.Equal(original.R, after.R);
            Assert.Equal(original.EmployeeId, after.EditorId); Assert.Equal(original.DocumentCount, after.DocumentCount);
            Assert.Null(await writer.RenameAsync(new(original.EmployeeId + 1, original.Id), "forbidden", default));
            int foreign = Assert.Single(await executor.QueryAsync<int>("Test.ForeignFolder",
                """
                    SELECT КодПапкиДокументов
                    FROM dbo.ПапкиДокументов
                    WHERE КодСотрудника = (
                        SELECT КодСотрудника
                        FROM Инвентаризация.dbo.Сотрудники
                        WHERE Login = 'docview.test.reviewer')
                    """, null, default));
            Assert.Null(await writer.RenameAsync(new(original.EmployeeId, foreign), "forbidden", default));
            Assert.Null(await writer.RenameAsync(new(original.EmployeeId), "forbidden", default));
        }
        finally { await writer.RenameAsync(key, original.Name, default); }
    }

    [SqlStandFact]
    public async Task FailedCancelledAndTimedOutWriteRollsBackBeforeConnectionReuse()
    {
        var executor = Executor(); var folder = await GuardedFolder(executor);
        var args = new { FolderId = folder.Id, Name = "Не сохранять — тест отката" };
        const string update = """
            UPDATE dbo.vwПапкиДокументов SET ПапкаДокументов = @Name
            WHERE КодПапкиДокументов = @FolderId; 
            """;
        await Assert.ThrowsAsync<DatabaseFailureException>(() => executor.WriteAsync<int>("Test.RollbackError",
            update + "RAISERROR('Synthetic failure',16,1); SELECT 1;", args, default));
        await AssertOriginal();
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => executor.WriteAsync<int>("Test.RollbackCancel",
            update + "WAITFOR DELAY '00:00:05'; SELECT 1;", args, cancellation.Token));
        await AssertOriginal();
        var error = await Assert.ThrowsAsync<DatabaseFailureException>(() => Executor(1).WriteAsync<int>("Test.RollbackTimeout",
            update + "WAITFOR DELAY '00:00:05'; SELECT 1;", args, default));
        Assert.Equal(DatabaseFailureKind.Timeout, error.Kind); await AssertOriginal();

        async Task AssertOriginal() => Assert.Equal(folder.Name,
            Assert.Single(await executor.QueryAsync<FolderState>("Test.AfterRollback", StateSql, args, default)).Name);
    }

    private const string StateSql = """
        SELECT f.КодПапкиДокументов AS Id,
        f.КодСотрудника AS EmployeeId,
        f.ПапкаДокументов AS Name,
        f.Parent AS ParentId,
        f.L,
        f.R,
        f.Изменил AS EditorId,
        (
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе w
            WHERE w.КодПапкиДокументов = f.КодПапкиДокументов) AS DocumentCount
        FROM dbo.vwПапкиДокументов f
        WHERE f.КодПапкиДокументов = @FolderId;
        """;

    private static async Task<FolderState> GuardedFolder(SqlDatabaseExecutor executor)
    {
        int id = Assert.Single(await executor.QueryAsync<int>("Test.FixtureGuard", """
            SELECT f.КодПапкиДокументов
            FROM dbo.vwПапкиДокументов f
            JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = f.КодСотрудника
            WHERE e.SID = SUSER_SID ()
            AND e.Login = 'docview.test.operator'
            AND e.Примечания = N'DOCVIEW-TEST-v1'
            AND f.ПапкаДокументов = 'Пустая тестовая папка'
            AND CAST (SERVERPROPERTY ('Edition') AS nvarchar (128)) LIKE '%Developer%'
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.РегистрацияРассылки)
            AND (
                SELECT COUNT (*)
                FROM dbo.Документы) = 140
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.Документы
                WHERE Описание NOT LIKE N'DOCVIEW-TEST-v1:%');
            """, null, default));
        return Assert.Single(await executor.QueryAsync<FolderState>("Test.FixtureFolder", StateSql, new { FolderId = id }, default));
    }

    private sealed record FolderState(int Id, int EmployeeId, string Name, int? ParentId, int L, int R, int EditorId, int DocumentCount);
}
