using System.Collections.Immutable;
using System.Data;
using Dapper;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Runs real provider SQL inside a rollback-only fixture, including all original authorization/audit triggers.</summary>
[Collection("SQL stand")]
public sealed class SubstitutionSqlStandTests
{
    [SqlStandFact]
    public async Task UncommittedGrantCannotAuthorizeASeparateProductionTransaction()
    {
        var store = new SqlDocumentWorkStore(FolderCreateSqlStandTests.Executor());
        await using (var fixture = await Fixture.CreateAsync())
        {
            await fixture.GrantAsync(0);
            using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.AddAsync(139, new(2), cancel.Token));
        }
        Assert.Null(await store.AddAsync(139, new(2), default));
        Assert.Single(await FolderCreateSqlStandTests.Executor().QueryAsync<int>("Test.NoDirtyWrite",
            """
                SELECT КодДокументаВРаботе
                FROM dbo.ДокументыВРаботе
                WHERE КодДокумента = 139
                AND КодСотрудника = 2
                """, null, default));
    }

    [SqlStandFact]
    public async Task ActiveSubstitutionReadsAndWritesCapturedEmployeeButNeverAdministersTheirFolders()
    {
        await using var db = await Fixture.CreateAsync();
        var reader = new SqlArchiveReader(db); var work = new SqlDocumentWorkStore(db);
        var batch = new WorkBatchService(new SqlWorkBatchStore(db), NullLogger<WorkBatchService>.Instance);
        var writer = new SqlFolderWriter(db);
        Assert.Single((await reader.GetWorkspaceAsync(default)).Employees);
        Assert.Null(await work.ReadAsync(139, 2, default));
        await db.GrantAsync(0);
        var workspace = await reader.GetWorkspaceAsync(default);
        Assert.Equal(new[] { 1, 2 }, workspace.Employees.Select(e => e.Id));
        Assert.False(workspace.Employees.Single(e => e.Id == 2).CanManageFolders);
        Assert.Single((await reader.GetDocumentsAsync(new(2, 4), new(), default)).Items);
        Assert.NotNull(await reader.GetDocumentAsync(new(2, 4), 139, default));
        Assert.Null(await work.ReadAsync(140, 2, default));
        Assert.Null(await work.AddAsync(140, new(2), default));
        Assert.Null(await work.AddAsync(139, new(2, 1), default));
        Assert.Null(await work.AddAsync(139, new(3), default));
        Assert.NotNull(await work.AddAsync(139, new(2), default));
        Assert.Equal(2, (await work.ReadAsync(139, 2, default))!.Placements.Count);
        Assert.Empty((await work.ReadAsync(139, 1, default))!.Placements);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.Audit", """
            SELECT Изменил
            FROM dbo.ДокументыВРаботе
            WHERE КодДокумента = 139
            AND КодСотрудника = 2
            AND КодПапкиДокументов IS NULL
            """, null, default)));
        Assert.Null(await writer.CreateAsync(new(2), "DV-SUB-denied", default));
        Assert.Null(await writer.RenameAsync(new(2, 4), "DV-SUB-denied", default));
        Assert.Null(await writer.DeleteAsync(new(2, 4), default));
        Assert.Null(await writer.MoveAsync(new(new(2, 4), new(2), FolderMoveKind.Into), default));
        await db.SeedMessageAsync();
        var request = new WorkBatchRequest(2, [139], [], true, true);
        var receipt = (await batch.ApplyAsync(request, default))!;
        Assert.Equal((0, 2, 1), (receipt.Added, receipt.Removed, receipt.ReadDocuments));
        Assert.Equal(new[] { 0, 1 }, await db.QueryAsync<int>("Test.ReadRecipients", """
            SELECT CASE WHEN p.Прочитано IS NULL THEN 0
            ELSE 1
            END
            FROM dbo.ПолучателиСообщений p
            JOIN dbo.Сообщения m ON m.КодСообщения = p.КодСообщения
            WHERE m.Сообщение = N'DV-SUB-fixture'
            ORDER BY p.КодСотрудникаПолучателя;
            """, null, default));
        var history = new WorkHistory(batch); history.RecordBatch(receipt);
        Assert.Equal(1, await history.ReplayAsync(false, 1, default));
        Assert.Equal(new[] { new WorkFolderKey(2), new WorkFolderKey(2, 4) }, (await work.ReadAsync(139, 2, default))!.Placements.Select(p => p.Folder));
        Assert.Equal(140, Assert.Single(await db.QueryAsync<int>("Test.Archive", """
            SELECT COUNT (*)
            FROM dbo.Документы
            """, null, default)));
    }

    [SqlStandFact]
    public async Task FutureAndRevokedAssignmentsRejectLoadedWorkCommandsAndHistory()
    {
        await using var db = await Fixture.CreateAsync();
        var reader = new SqlArchiveReader(db); var work = new SqlDocumentWorkStore(db);
        var batch = new WorkBatchService(new SqlWorkBatchStore(db), NullLogger<WorkBatchService>.Instance);
        await db.GrantAsync(1);
        Assert.Single((await reader.GetWorkspaceAsync(default)).Employees);
        Assert.Null(await work.ReadAsync(139, 2, default)); Assert.Null(await work.AddAsync(139, new(2), default));
        Assert.Null(await batch.ApplyAsync(new(2, [139], [], true), default));
        await db.ResetGrantAsync(); await db.GrantAsync(0);
        Assert.NotNull(await batch.ReadAsync(2, [139], default));
        var history = new WorkHistory(batch); history.RecordAdded((await work.AddAsync(139, new(2), default))!);
        await db.ResetGrantAsync();
        Assert.Null(await work.ReadAsync(139, 2, default)); Assert.Null(await work.AddAsync(139, new(2, 4), default));
        Assert.Null(await batch.ApplyAsync(new(2, [139], [new(new(2, 4), false)]), default));
        Assert.Null(await batch.ApplyAsync(new(2, [139], [], true, true), default));
        Assert.Equal(0, await history.ReplayAsync(false, 1, default)); Assert.Single(history.Undo);
        Assert.Empty((await reader.GetDocumentsAsync(new(2, 4), new(), default)).Items);
        Assert.Null(await reader.GetDocumentAsync(new(2, 4), 139, default));
        Assert.Single((await reader.GetWorkspaceAsync(default)).Employees);
        Assert.Equal(1, Assert.Single(await db.QueryAsync<int>("Test.Preserved", """
            SELECT COUNT (*)
            FROM dbo.ДокументыВРаботе
            WHERE КодДокумента = 139
            AND КодСотрудника = 2
            """, null, default)));
    }

    /// <summary>Test-only execution boundary: a single connection/transaction sees its own uncommitted grants.
    /// Never commits. Original business triggers run; no schema, SQL login or SQL database-role changes.
    /// Application role 31 and two synthetic positions only satisfy the existing substitution-management trigger.</summary>
    internal sealed class Fixture(SqlConnection connection, SqlTransaction transaction) : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor, IBoundedProcedureQueryExecutor, IOriginalCatalogQueryExecutor, IAsyncDisposable
    {
        private SqlFixtureSnapshot baseline = null!;
        internal static async Task<Fixture> CreateAsync()
        {
            await FolderCreateSqlStandTests.Guard(FolderCreateSqlStandTests.Executor());
            var baseline = await SqlFixtureSnapshot.ReadAsync(FolderCreateSqlStandTests.Executor());
            var connection = new SqlConnection("Server=localhost;Database=Документы;Integrated Security=true;Encrypt=true;TrustServerCertificate=true;Connect Timeout=5;ConnectRetryCount=0;Application Name=DocView.SubstitutionTests");
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            SqlTransaction? transaction = null; Fixture? fixture = null;
            try
            {
                await connection.OpenAsync(deadline.Token); transaction = (SqlTransaction)await connection.BeginTransactionAsync(deadline.Token);
                fixture = new Fixture(connection, transaction) { baseline = baseline };
                await fixture.ExecuteAsync("""
                    IF EXISTS (
                        SELECT 1
                        FROM Инвентаризация.dbo.Должности)
                    OR EXISTS (
                        SELECT 1
                        FROM Инвентаризация.dbo.ЗамещенияСотрудников)
                    OR EXISTS (
                        SELECT 1
                        FROM Инвентаризация.dbo.Роли)
                    OR EXISTS (
                        SELECT 1
                        FROM Инвентаризация.dbo.РолиСотрудников)
                    BEGIN
                        RAISERROR ('Substitution fixture requires empty auxiliary tables', 16, 1);
                        RETURN;
                    END;
                    INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (31, 'DV-SUB-fixture');
                    INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (31, 1);
                    DECLARE @Company int = (
                        SELECT КодЛицаЗаказчика
                        FROM Инвентаризация.dbo.Сотрудники
                        WHERE КодСотрудника = 1);
                    INSERT Инвентаризация.dbo.Должности (Должность, КодЛица, КодСотрудника) VALUES ('DV-SUB-chief', @Company, 1);
                    DECLARE @Parent int = (
                        SELECT КодДолжности
                        FROM Инвентаризация.dbo.Должности
                        WHERE Должность = 'DV-SUB-chief');
                    INSERT Инвентаризация.dbo.Должности (Должность, КодЛица, КодСотрудника, Parent) VALUES ('DV-SUB-reviewer', @Company,
                        2, @Parent);
                    SAVE TRANSACTION BeforeGrant;
                    """);
                return fixture;
            }
            catch (Exception setupError)
            {
                try
                {
                    if (fixture is not null) await fixture.DisposeAsync();
                    else { if (transaction is not null) await transaction.DisposeAsync(); await connection.DisposeAsync(); }
                }
                catch (Exception cleanupError) { throw new AggregateException("Fixture setup and cleanup failed", setupError, cleanupError); }
                throw;
            }
        }
        internal Task GrantAsync(int startDays) => ExecuteAsync("""
            INSERT Инвентаризация.dbo.ЗамещенияСотрудников (От, До, КодСотрудникаЗамещаемого, КодСотрудникаЗамещающего, Примечания) VALUES (CONVERT (date,
                    DATEADD (day, @StartDays, GETDATE ())), CONVERT (date, DATEADD (day, 3, GETDATE ())), 2, 1, 'DV-SUB-fixture');
            """, new { StartDays = startDays });
        internal Task SeedMessageAsync() => ExecuteAsync("""
            INSERT dbo.Сообщения (Сообщение, КодДокумента, КодСотрудникаОтправителя, Отправитель) VALUES (N'DV-SUB-fixture',
                139, 1, 'test');
            DECLARE @Message int = CONVERT (int, SCOPE_IDENTITY ());
            INSERT dbo.ПолучателиСообщений (КодСообщения, КодСотрудникаПолучателя) VALUES (@Message, 1),
            (@Message, 2);
            """);
        // The legacy trigger retains active/expired assignments on DELETE; rollback restores the exact pre-test data instead.
        internal Task ResetGrantAsync() => ExecuteAsync("ROLLBACK TRANSACTION BeforeGrant; SAVE TRANSACTION BeforeGrant;");
        internal Task ExecuteAsync(string sql, object? parameters = null) => connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, commandTimeout: 20));
        /// <summary>Seeds one synthetic catalog row in this guarded rollback transaction, without legacy named-login catalog administration.</summary>
        /// <remarks>Bulk copy omits FireTriggers only for setup of dbo.Штампы; constraints remain checked. This does not
        /// test the catalog administration workflow. All signature placement/removal tests execute original triggers normally.</remarks>
        internal async Task<int> SeedStampAsync(byte[] bytes)
        {
            string caption = "DOCVIEW-TEST-" + Guid.NewGuid().ToString("N");
            using var table = new DataTable();
            table.Columns.Add("Штамп", typeof(string)); table.Columns.Add("ШтампEN", typeof(string));
            table.Columns.Add("Изображение", typeof(byte[])); table.Columns.Add("Удален", typeof(byte));
            table.Columns.Add("СлучайныйПоворот", typeof(int));
            table.Rows.Add(caption, caption, bytes, (byte)0, 8);
            using var copy = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction)
            { DestinationTableName = "dbo.Штампы", BulkCopyTimeout = 20, BatchSize = 1 };
            foreach (DataColumn column in table.Columns) copy.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await copy.WriteToServerAsync(table);
            return (await QueryAsync<int>("Test.StampFixture", """
                SELECT КодШтампа
                FROM dbo.Штампы
                WHERE Штамп = @Caption
                """, new { Caption = caption }, default)).Single();
        }
        public async Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) =>
            (await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, transaction, commandTimeout: 20, commandType: type, cancellationToken: token))).AsList();
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => QueryAsync<T>(name, sql, parameters, token, type);
        /// <summary>Runs original effectful calls inside this test's rollback isolation, never a production transaction strategy.</summary>
        public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text) => QueryAsync<T>(name, sql, parameters, token, type);
        /// <summary>Original bounded read RPC inside fixture-only rollback; consumes the complete result before returning mapped rows.</summary>
        public Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters,
            int maximumRows, CancellationToken token) => ReadOriginalRowsAsync<T>(name, procedure, parameters, maximumRows, false, token);
        /// <summary>Original catalog fallback effects remain inside this fixture's external rollback.</summary>
        public Task<IReadOnlyList<T>> ReadCatalogProcedureAsync<T>(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters,
            int maximumRows, CancellationToken token)
        {
            Assert.True(procedure is "sp_TreeSubNodes" or "sp_DocsList");
            return ReadOriginalRowsAsync<T>(name, procedure, parameters, maximumRows, true, token);
        }
        private async Task<IReadOnlyList<T>> ReadOriginalRowsAsync<T>(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters,
            int maximumRows, bool catalog, CancellationToken token)
        {
            Assert.InRange(maximumRows, 1, 4096);
            await using var command = new SqlCommand(procedure, connection, transaction) { CommandType = CommandType.StoredProcedure, CommandTimeout = 20 };
            foreach (var descriptor in parameters)
            {
                Assert.Equal(ParameterDirection.Input, descriptor.Direction);
                var parameter = new SqlParameter(descriptor.Name, descriptor.Type) { Direction = descriptor.Direction, Value = descriptor.Value };
                if (descriptor.Size is { } size) parameter.Size = size;
                if (descriptor.Precision is { } precision) parameter.Precision = precision;
                if (descriptor.Scale is { } scale) parameter.Scale = scale;
                command.Parameters.Add(parameter);
            }
            await using var reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, token);
            List<T> rows = []; bool mapped = false;
            do
            {
                if (reader.FieldCount == 0) continue;
                Assert.False(mapped); mapped = true; var parse = reader.GetRowParser<T>();
                while (await reader.ReadAsync(token))
                {
                    if (rows.Count == maximumRows) throw new DatabaseResultCapacityException(Guid.NewGuid(), catalog);
                    rows.Add(parse(reader));
                }
            } while (await reader.NextResultAsync(token));
            Assert.True(mapped || catalog); token.ThrowIfCancellationRequested(); return rows.AsReadOnly();
        }
        /// <summary>Executes an unchanged original RPC in external test rollback isolation; never a production transaction strategy.</summary>
        public async Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure,
            ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            await using var command = new SqlCommand(procedure, connection, transaction) { CommandType = CommandType.StoredProcedure, CommandTimeout = 20 };
            foreach (var descriptor in parameters)
            {
                var parameter = new SqlParameter(descriptor.Name, descriptor.Type) { Direction = descriptor.Direction, Value = descriptor.Value };
                if (descriptor.Size is { } size) parameter.Size = size;
                if (descriptor.Precision is { } precision) parameter.Precision = precision;
                if (descriptor.Scale is { } scale) parameter.Scale = scale;
                command.Parameters.Add(parameter);
            }
            int affected = await command.ExecuteNonQueryAsync(token);
            return new(Guid.NewGuid(), affected, command.Parameters.Cast<SqlParameter>().Where(value => value.Direction != ParameterDirection.Input)
                .Select(value => new DatabaseParameterObservation(value.ParameterName, value.Value)).ToImmutableArray());
        }
        public async ValueTask DisposeAsync()
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try { if (transaction.Connection is not null) await transaction.RollbackAsync(deadline.Token); }
            finally { await transaction.DisposeAsync(); await connection.DisposeAsync(); }
            Assert.Equal(baseline, await SqlFixtureSnapshot.ReadAsync(FolderCreateSqlStandTests.Executor()));
        }
    }
}
