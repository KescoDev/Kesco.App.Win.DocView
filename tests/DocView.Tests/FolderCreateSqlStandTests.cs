using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Reversible DML on the guarded synthetic stand; preserves all pre-existing folders and never changes schema.</summary>
[Collection("SQL stand")]
public sealed class FolderCreateSqlStandTests
{
    private const string Connection = "Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.FolderCreateTests";
    internal static SqlDatabaseExecutor Executor(int timeout = 25) => new(Connection, NullLogger<SqlDatabaseExecutor>.Instance, timeout);

    [SqlStandFact]
    public async Task RootNestedDuplicateAndConcurrentCreatesKeepTriggerHierarchyAndRejectForgedDestinations()
    {
        var executor = Executor(); int employee = await Guard(executor);
        var writer = new SqlFolderWriter(executor); var reader = new SqlArchiveReader(executor);
        var before = await ReadTree(executor); string name = "DV-CREATE-" + Guid.NewGuid().ToString("N");
        try
        {
            var root = await writer.CreateAsync(new(employee), name, default); Assert.NotNull(root); Assert.Null(root.ParentId);
            var child = await writer.CreateAsync(root.Key, name, default); Assert.NotNull(child); Assert.Equal(root.Key.FolderId, child.ParentId);
            var parallel = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => writer.CreateAsync(root.Key, name, default)));
            Assert.All(parallel, item => Assert.NotNull(item));
            var created = new[] { root, child }.Concat(parallel.Select(x => x!)).ToArray();
            Assert.Equal(6, created.Select(x => x.Key).Distinct().Count());
            var after = await ReadTree(executor); Assert.Equal(before.Count + 6, after.Count);
            var parentRow = after.Single(x => x.Id == root.Key.FolderId);
            foreach (var folder in created)
            {
                var stored = after.Single(x => x.Id == folder.Key.FolderId);
                Assert.Equal(employee, stored.EmployeeId); Assert.Equal(employee, stored.EditorId); Assert.Equal(name, stored.Name);
                Assert.Equal(folder.ParentId, stored.ParentId); Assert.Equal(folder.SortOrder, stored.L);
                Assert.Empty((await reader.GetDocumentsAsync(folder.Key, new(), default)).Items);
                if (folder != root) { Assert.True(stored.L > parentRow.L); Assert.True(stored.R < parentRow.R); }
            }
            var endpoints = after.SelectMany(x => new[] { x.L, x.R }).Order().ToArray();
            Assert.Equal(Enumerable.Range(1, after.Count * 2), endpoints);
            Assert.All(after, row => Assert.True(row.L < row.R));
            int foreignId = before.Single(x => x.EmployeeId != employee).Id;
            Assert.Null(await writer.CreateAsync(new(employee + 1), name, default));
            Assert.Null(await writer.CreateAsync(new(employee, foreignId), name, default));
            Assert.Null(await writer.CreateAsync(new(employee, int.MaxValue), name, default));
            Assert.Equal(after.Count, (await ReadTree(executor)).Count);
        }
        finally { await Cleanup(executor, employee, name); }
        Assert.Equal(before, await ReadTree(executor));
    }

    [SqlStandFact]
    public async Task CancelledBlockedCreationRollsBackAndLegacyOversizeInputFailsWithoutTruncation()
    {
        var executor = Executor(); int employee = await Guard(executor);
        var before = await ReadTree(executor); string name = "DV-CREATE-" + Guid.NewGuid().ToString("N");
        try
        {
            // Own a real conflicting lock to exercise cancellation while waiting, not a timing guess before connection open.
            await using (var connection = new SqlConnection(Connection))
            {
                await connection.OpenAsync(); await using var transaction = await connection.BeginTransactionAsync();
                await using var command = connection.CreateCommand(); command.Transaction = (SqlTransaction)transaction;
                command.CommandText = """
                    SELECT COUNT (*)
                    FROM dbo.ПапкиДокументов WITH (TABLOCKX, HOLDLOCK)
                    """;
                await command.ExecuteScalarAsync();
                using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SqlFolderWriter(executor).CreateAsync(new(employee), name, cancel.Token));
                await transaction.RollbackAsync();
            }
            Assert.Equal(before, await ReadTree(executor));
            // Legacy passes full text into varchar(50). Explicit rollback also protects the stand if that assumption regresses.
            int error = Assert.Single(await executor.QueryAsync<int>("Test.LegacyCreateLength", """
                SET ANSI_WARNINGS ON;
                BEGIN
                TRANSACTION;
                BEGIN
                    TRY
                    INSERT dbo.vwПапкиДокументов (ПапкаДокументов) VALUES (@Name);
                    ROLLBACK TRANSACTION;
                    SELECT 0;
                END TRY
                BEGIN
                    CATCH
                    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
                    SELECT ERROR_NUMBER ();
                END CATCH;
                """, new { Name = new string('я', 51) }, default));
            Assert.Contains(error, new[] { 8152, 2628 });
        }
        finally { await Cleanup(executor, employee, name); }
        Assert.Equal(before, await ReadTree(executor));
    }

    internal static async Task<int> Guard(SqlDatabaseExecutor executor) => Assert.Single(await executor.QueryAsync<int>("Test.CreateGuard", """
        SELECT КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ()
        AND Login = 'docview.test.operator'
        AND Примечания = N'DOCVIEW-TEST-v1'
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

    internal static Task<IReadOnlyList<TreeRow>> ReadTree(SqlDatabaseExecutor executor) => executor.QueryAsync<TreeRow>("Test.Tree", """
        SELECT КодПапкиДокументов AS Id,
        КодСотрудника AS EmployeeId,
        Parent AS ParentId,
        ПапкаДокументов AS Name,
        L,
        R,
        Изменил AS EditorId
        FROM dbo.ПапкиДокументов
        ORDER BY КодПапкиДокументов;
        """, null, default);

    internal static async Task Cleanup(SqlDatabaseExecutor executor, int employee, string name)
    {
        // Reverse nested-set order deletes children before their parent; only this run's empty, synthetic rows qualify.
        await Guard(executor);
        var rows = (await ReadTree(executor)).Where(x => x.EmployeeId == employee && x.Name == name).OrderByDescending(x => x.L);
        foreach (var row in rows)
            await executor.WriteAsync<int>("Test.CreateCleanup", """
                IF EXISTS (
                    SELECT 1
                    FROM dbo.ПапкиДокументов
                    WHERE Parent = @Id)
                OR EXISTS (
                    SELECT 1
                    FROM dbo.ДокументыВРаботе
                    WHERE КодПапкиДокументов = @Id)
                RAISERROR ('Cleanup refuses nonempty fixture folder', 16, 1);
                ELSE
                DELETE dbo.vwПапкиДокументов
                WHERE КодПапкиДокументов = @Id
                AND КодСотрудника = @EmployeeId
                AND ПапкаДокументов = @Name;
                SELECT 1;
                """, new { row.Id, EmployeeId = employee, Name = name }, default);
    }

    internal sealed record TreeRow(int Id, int EmployeeId, int? ParentId, string Name, int L, int R, int EditorId);
}
