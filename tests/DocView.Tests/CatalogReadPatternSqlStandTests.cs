using System.Collections.Immutable;
using System.Data;
using System.Transactions;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Microsoft.Extensions.Logging.Abstractions;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Source metadata RPC descriptors, display bound and truthful failure under external stand rollback.</summary>
[Collection("SQL stand")]
public sealed class CatalogReadPatternSqlStandTests
{
    [SqlStandFact]
    public async Task SourceProceduresUseOnlyOriginalVarCharPathAndReturnOnlyVisualPages()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.None);
        var boundary = new Boundary(db); var store = new SqlCatalogStore(boundary);
        var page = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(0, 17), default);
        Assert.Equal(17, page.Items.Count); Assert.True(page.HasMore); Assert.False(page.ReachedOriginalLimit);
        Assert.Equal("sp_DocsList", boundary.Procedure); Assert.Equal(1001, boundary.Maximum);
        Assert.DoesNotContain(page.Items, x => x.DocumentId is 139 or 140);
        prefs = await ChangeGrouping(db, prefs, CatalogGrouping.PersonType);
        var children = await store.ReadChildrenAsync(CatalogPath.Root, prefs, new(0, 1), default);
        Assert.Equal("sp_TreeSubNodes", boundary.Procedure); Assert.Equal(4096, boundary.Maximum);
        Assert.InRange(children.Items.Count, 0, 1);
        if (children.Items.Count == 1)
            Assert.Equal(0, await store.LocateChildAsync(CatalogPath.Root, children.Items[0].Path, prefs, default));
    }

    [SqlStandFact]
    public async Task OriginalEarlyReturnWithoutResultIsAnEmptyPageNotAnExecutionFailure()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.PersonType);
        var store = new SqlCatalogStore(new Boundary(db));
        Assert.Empty((await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(), default)).Items);
        prefs = await ChangeGrouping(db, prefs, CatalogGrouping.None);
        Assert.Empty((await store.ReadChildrenAsync(CatalogPath.Root, prefs, new(), default)).Items);
    }

    [SqlStandFact]
    public async Task OriginalDisplayTop1001CannotBeBypassedByClientPagesOrCodesOnly()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.None);
        await db.ExecuteAsync("""
            INSERT dbo.Документы (КодТипаДокумента, НазваниеДокумента, НомерДокумента, Описание)
            SELECT TOP (1050) 1,
            N'Синтетический каталог',
            N'DV-CATALOG-BOUND',
            N'DOCVIEW-TEST-v1:CATALOG-BOUND'
            FROM sys.all_objects;
            """);
        Assert.True(Assert.Single(await db.QueryAsync<int>("Test.CatalogCount", """
            SELECT COUNT(*)
            FROM dbo.vwДокументы
            """, null, default)) > 1001);
        var boundary = new Boundary(db); var store = new SqlCatalogStore(boundary);
        var first = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(0, 100), default);
        var final = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(1000, 100), default);
        var beyond = await store.ReadDocumentsAsync(CatalogPath.Root, prefs, new(1100, 100), default);
        Assert.True(first.ReachedOriginalLimit); Assert.True(first.HasMore);
        Assert.True(final.ReachedOriginalLimit); Assert.Single(final.Items); Assert.False(final.HasMore);
        Assert.Empty(beyond.Items); Assert.True(beyond.ReachedOriginalLimit);
        Assert.Equal(3, boundary.Calls);
    }

    [SqlStandFact]
    public async Task OversizedOriginalChildrenHaveNoPartialPageOrAutomaticRetry()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.PersonType);
        var boundary = new Boundary(db) { Overflow = true };
        var error = await Assert.ThrowsAsync<CatalogCapacityException>(() => new SqlCatalogStore(boundary).ReadChildrenAsync(CatalogPath.Root, prefs, new(), default));
        Assert.True(error.MayHaveChangedSettings); Assert.Equal(1, boundary.Calls); Assert.Equal(1, boundary.Checks);
    }

    [SqlStandFact]
    public async Task LostOriginalResponseCarriesPossibleSettingsEffectsWithoutRetry()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.None);
        var boundary = new Boundary(db) { LoseResponse = true };
        var error = await Assert.ThrowsAsync<CatalogAccessException>(() => new SqlCatalogStore(boundary).ReadDocumentsAsync(CatalogPath.Root, prefs, new(), default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(1, boundary.Calls);
    }

    [SqlStandFact]
    public async Task ChangedSettingsAfterRpcDiscardTheOriginalPageWithoutRebasingOrRepeatingIt()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, CatalogGrouping.None);
        var boundary = new Boundary(db) { ChangeSettings = true };
        var error = await Assert.ThrowsAsync<CatalogAccessException>(() => new SqlCatalogStore(boundary).ReadDocumentsAsync(CatalogPath.Root, prefs, new(), default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(1, boundary.Calls); Assert.Equal(2, boundary.Checks);
    }

    [Fact]
    public async Task CatalogReadRejectsUnreviewedProcedureBeforeAnyConnectionIsOpened()
    {
        var db = new SqlDatabaseExecutor("invalid", NullLogger<SqlDatabaseExecutor>.Instance);
        await Assert.ThrowsAsync<ArgumentException>(() => db.ReadCatalogProcedureAsync<object>("Test.Unreviewed", "sp_Mutation", [], 1, default));
    }

    [SqlStandFact]
    public async Task NativeExecutorConsumesOriginalRowsOrEarlyReturnWithoutChangingExistingSettings()
    {
        var db = FolderCreateSqlStandTests.Executor(); await FolderCreateSqlStandTests.Guard(db);
        const string snapshot = """
            SELECT ПорядокГруппировки AS Grouping,
            КодЛица AS Organization,
            ДокументыПодуровней AS Sublevels,
            ФильтрДатыДокумента AS DocumentFilter,
            ФильтрДатыАрхивирования AS ArchiveFilter
            FROM dbo.vwНастройки;
            """;
        var before = Assert.Single(await db.QueryAsync<SettingsRow>("Test.NativeCatalogSettings", snapshot, null, default));
        Assert.NotNull(before.Grouping);
        var path = ImmutableArray.Create(new DatabaseProcedureParameter("@Path", SqlDbType.VarChar, "|"));
        var nodes = await db.ReadCatalogProcedureAsync<NativeNodeRow>("Test.NativeCatalogChildren", "sp_TreeSubNodes", path, 4096, default);
        var documents = await db.ReadCatalogProcedureAsync<NativeDocumentRow>("Test.NativeCatalogDocuments", "sp_DocsList", path, 1001, default);
        Assert.InRange(nodes.Count, 0, 4096); Assert.All(nodes, row => CatalogPath.Parse(row.Key));
        Assert.InRange(documents.Count, 0, 1001); Assert.DoesNotContain(documents, row => row.КодДокумента is 139 or 140);
        Assert.Equal(before, Assert.Single(await db.QueryAsync<SettingsRow>("Test.NativeCatalogSettingsAfter", snapshot, null, default)));
    }

    private sealed record SettingsRow(string? Grouping, int? Organization, bool? Sublevels, short? DocumentFilter, short? ArchiveFilter);
    private sealed class NativeNodeRow { public string Key { get; set; } = ""; }
    private sealed class NativeDocumentRow { public int КодДокумента { get; set; } }

    [Fact]
    public async Task CatalogReadRejectsAmbientTransactionBeforeAnyConnectionIsOpened()
    {
        var db = new SqlDatabaseExecutor("invalid", NullLogger<SqlDatabaseExecutor>.Instance);
        using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.ReadCatalogProcedureAsync<object>("Test.Ambient", "sp_DocsList", [], 1001, default));
    }

    private static async Task<CatalogPreferences> Initialize(Fixture db, CatalogGrouping grouping)
    {
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (11, 'DV-catalog-pattern');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (11, 1);
            """);
        var prefs = new CatalogPreferences(null, grouping);
        Assert.Equal(CatalogWriteOutcome.Completed, (await new SqlCatalogStore(db).SavePreferencesAsync(prefs, null, default)).Outcome);
        return prefs;
    }

    private static async Task<CatalogPreferences> ChangeGrouping(Fixture db, CatalogPreferences previous, CatalogGrouping grouping)
    {
        var prefs = new CatalogPreferences(null, grouping);
        Assert.Equal(CatalogWriteOutcome.Completed, (await new SqlCatalogStore(db).SavePreferencesAsync(prefs, previous, default)).Outcome);
        return prefs;
    }

    /// <summary>No mutation boundary is available to the read adapter; original RPC and read-only guard are observed.</summary>
    private sealed class Boundary(Fixture inner) : ITransactionalDatabaseExecutor, IOriginalCatalogQueryExecutor
    {
        internal int Calls, Checks, Maximum;
        internal string? Procedure;
        internal bool Overflow, LoseResponse, ChangeSettings;
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
            => throw new InvalidOperationException("Catalog reads must not introduce a client mutation transaction.");
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.Equal("Catalog.OriginalReadContext", name); Checks++;
            Assert.DoesNotContain("ROW_NUMBER", sql, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("INSERT", sql, StringComparison.OrdinalIgnoreCase);
            return inner.QueryAsync<T>(name, sql, parameters, token, type);
        }
        public async Task<IReadOnlyList<T>> ReadCatalogProcedureAsync<T>(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token)
        {
            Calls++; Procedure = procedure; Maximum = maximumRows;
            var path = Assert.Single(parameters); Assert.Equal("@Path", path.Name); Assert.Equal(SqlDbType.VarChar, path.Type);
            Assert.Equal(ParameterDirection.Input, path.Direction); Assert.Null(path.Size);
            Assert.True(procedure is "sp_TreeSubNodes" or "sp_DocsList");
            if (Overflow) throw new DatabaseResultCapacityException(Guid.NewGuid(), true);
            var rows = await inner.ReadCatalogProcedureAsync<T>(name, procedure, parameters, maximumRows, token);
            if (ChangeSettings) await inner.ExecuteAsync("""
                UPDATE dbo.vwНастройки SET ФильтрДатыДокумента = 1;
                """);
            if (LoseResponse) throw new DatabaseFailureException(DatabaseFailureKind.Execution, Guid.NewGuid(), true);
            return rows;
        }
    }
}
