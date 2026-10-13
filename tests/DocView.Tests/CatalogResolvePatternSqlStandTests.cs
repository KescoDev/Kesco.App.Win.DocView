using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;
using DocView.Persistence.SqlServer;
using Fixture = DocView.Tests.SubstitutionSqlStandTests.Fixture;

namespace DocView.Tests;

/// <summary>Original full-path wire, server date effects and independent receipts; every stand mutation rolls back.</summary>
[Collection("SQL stand")]
public sealed class CatalogResolvePatternSqlStandTests
{
    [SqlStandFact]
    public async Task OriginalOutputDirectionsNullsAndSizeArePreservedAndSavedPathUsesKodZero()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 0);
        var boundary = new Boundary(db); var store = new SqlCatalogStore(boundary);
        Assert.Equal(CatalogPath.Root, (await store.ResolveAsync(125, CatalogPath.Root, prefs, default)).Path);
        Assert.Equal(4, boundary.Parameters.Length);
        var path = boundary.Parameters[0]; Assert.Equal("@Path", path.Name); Assert.Equal(SqlDbType.VarChar, path.Type); Assert.Equal("|", path.Value); Assert.Null(path.Size);
        Assert.Equal(125, boundary.Parameters[1].Value); Assert.Equal(SqlDbType.Int, boundary.Parameters[1].Type);
        var full = boundary.Parameters[2]; Assert.Equal("@FullPath", full.Name); Assert.Equal(SqlDbType.VarChar, full.Type);
        Assert.Equal(DBNull.Value, full.Value); Assert.Equal(ParameterDirection.InputOutput, full.Direction); Assert.Equal(2000, full.Size);
        var valid = boundary.Parameters[3]; Assert.Equal("@ValidKod", valid.Name); Assert.Equal(SqlDbType.TinyInt, valid.Type);
        Assert.Equal(DBNull.Value, valid.Value); Assert.Equal(ParameterDirection.InputOutput, valid.Direction); Assert.Null(valid.Size);
        Assert.Equal(new[] { CatalogPath.Root }, await store.ReadRouteAsync(CatalogPath.Root, prefs, default));
        Assert.Equal(0, boundary.Parameters[1].Value); Assert.Equal(2, boundary.Calls);
        Assert.Null((await store.ResolveAsync(139, CatalogPath.Root, prefs, default)).Path);
    }

    [SqlStandFact]
    public async Task OriginalResolveUsesSavedAtEvenWhenDocumentDateExcludesTheDisplayRow()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 1);
        await db.ExecuteAsync("""
            UPDATE dbo.Документы SET ДатаДокумента = '20000101',
            Сохранено = GETUTCDATE ()
            WHERE КодДокумента = 125;
            """);
        var store = new SqlCatalogStore(new Boundary(db));
        var result = await store.ResolveAsync(125, CatalogPath.Root, prefs, default);
        Assert.Equal(CatalogPath.Root, result.Path); Assert.Null(result.ReconciledSession);
        Assert.DoesNotContain((await new SqlCatalogStore(db).ReadDocumentsAsync(CatalogPath.Root, prefs, new(), default)).Items, x => x.DocumentId == 125);
        Assert.Equal(1, await DocumentFilter(db));
    }

    [SqlStandFact]
    public async Task CatalogHintDoesNotResetSourceSavedDateFilter()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 1); await OldSavedAt(db);
        var result = await new SqlCatalogStore(new Boundary(db)).ResolveAsync(125, CatalogPath.Root, prefs, default);
        Assert.Null(result.Path); Assert.Null(result.ReconciledSession); Assert.Equal(1, await DocumentFilter(db));
    }

    [SqlStandFact]
    public async Task CapturedNoncatalogHintResetsOnlyTheSourceDocumentFilterAndReturnsVerifiedSession()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 1); await OldSavedAt(db);
        var boundary = new Boundary(db); var hint = new CatalogResolutionHint("stand:return-context");
        var result = await new SqlCatalogStore(boundary).ResolveOriginalAsync(125, hint, prefs, default);
        Assert.Equal(hint.Value, boundary.Parameters[0].Value); Assert.Equal(CatalogPath.Root, result.Path);
        Assert.Equal(0, result.ReconciledSession!.Preferences!.DocumentDateFilter); Assert.Equal(0, await DocumentFilter(db));
        Assert.Equal(prefs.Grouping, result.ReconciledSession.Preferences.Grouping); Assert.Equal(prefs.ArchiveDateFilter, result.ReconciledSession.Preferences.ArchiveDateFilter);
        Assert.Equal(1, boundary.Calls); Assert.Equal(1, boundary.Receipts);
    }

    [SqlStandTheory]
    [InlineData(Fault.LostResponse)]
    [InlineData(Fault.ReceiptFailure)]
    [InlineData(Fault.ChangedGrouping)]
    [InlineData(Fault.InvalidFlag)]
    public async Task LaterFaultDoesNotUndoOriginalServerFilterEffectOrRetry(Fault fault)
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 1); await OldSavedAt(db);
        var boundary = new Boundary(db) { Failure = fault };
        var error = await Assert.ThrowsAsync<CatalogAccessException>(() => new SqlCatalogStore(boundary).ResolveOriginalAsync(125, new("stand:return-context"), prefs, default));
        Assert.True(error.CommitOutcomeUnknown); Assert.Equal(0, await DocumentFilter(db)); Assert.Equal(1, boundary.Calls);
        if (fault == Fault.ChangedGrouping)
            Assert.Equal("T", Assert.Single(await db.QueryAsync<string>("Test.ConcurrentGrouping", """
                SELECT ПорядокГруппировки
                FROM dbo.vwНастройки
                """, null, default)));
    }

    [SqlStandFact]
    public async Task LateCallerCancellationDoesNotEraseNormallyAcknowledgedSettingsReceipt()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 1); await OldSavedAt(db);
        using var cancel = new CancellationTokenSource(); var boundary = new Boundary(db) { CancelAfterRpc = cancel };
        var result = await new SqlCatalogStore(boundary).ResolveOriginalAsync(125, new("stand:return-context"), prefs, cancel.Token);
        Assert.True(cancel.IsCancellationRequested); Assert.Equal(0, result.ReconciledSession!.Preferences!.DocumentDateFilter);
        Assert.Equal(1, boundary.Calls); Assert.Equal(1, boundary.Receipts);
    }

    [SqlStandFact]
    public async Task OriginalSavedTypeRouteIsReturnedRatherThanClientRecomputedAndMissingTypeRemainsUnavailable()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 0);
        var grouped = new CatalogPreferences(null, CatalogGrouping.Type);
        Assert.Equal(CatalogWriteOutcome.Completed, (await new SqlCatalogStore(db).SavePreferencesAsync(grouped, prefs, default)).Outcome);
        await db.ExecuteAsync("""
            UPDATE dbo.ТипыДокументов SET Parent = 1
            WHERE КодТипаДокумента = 2;
            """);
        var boundary = new Boundary(db); var store = new SqlCatalogStore(boundary);
        var route = await store.ReadRouteAsync(CatalogPath.Parse("|\\T:2"), grouped, default);
        Assert.Equal(new[] { "|", "|\\T:1", "|\\T:2" }, route.Select(x => x.Value)); Assert.Equal(0, boundary.Parameters[1].Value);
        await Assert.ThrowsAsync<CatalogPathUnavailableException>(() => store.ReadRouteAsync(CatalogPath.Parse("|\\T:999999"), grouped, default));
    }

    private static Task OldSavedAt(Fixture db) => db.ExecuteAsync("""
        UPDATE dbo.Документы SET Сохранено = '20000101',
        ДатаДокумента = GETUTCDATE ()
        WHERE КодДокумента = 125;
        """);
    [SqlStandFact]
    public async Task PersonOnlyHintRemainsValidForTypeThenPersonGroupingAndIsSentUnchanged()
    {
        await using var db = await Fixture.CreateAsync(); var prefs = await Initialize(db, 0);
        var grouped = new CatalogPreferences(null, CatalogGrouping.TypePerson);
        Assert.Equal(CatalogWriteOutcome.Completed, (await new SqlCatalogStore(db).SavePreferencesAsync(grouped, prefs, default)).Outcome);
        var boundary = new Boundary(db); var store = new SqlCatalogStore(boundary);
        var browser = new CatalogBrowser(store, store, store, store, Microsoft.Extensions.Logging.Abstractions.NullLogger<CatalogBrowser>.Instance);
        var hint = CatalogPath.Parse("|\\L:2"); Assert.False(grouped.Accepts(hint));
        var result = await browser.ResolveAsync(125, hint, grouped, default);
        Assert.Equal(hint.Value, boundary.Parameters[0].Value); Assert.Equal("TL", result.Path!.Order); Assert.Equal(2, result.Path.PersonId);
    }
    private static async Task<int> DocumentFilter(Fixture db) => Assert.Single(await db.QueryAsync<int>("Test.DocumentFilter", """
        SELECT CONVERT (int, ФильтрДатыДокумента)
        FROM dbo.vwНастройки;
        """, null, default));
    private static async Task<CatalogPreferences> Initialize(Fixture db, int filter)
    {
        await db.ExecuteAsync("""
            INSERT Инвентаризация.dbo.Роли (КодРоли, Роль) VALUES (11, 'DV-resolve-pattern');
            INSERT Инвентаризация.dbo.РолиСотрудников (КодРоли, КодСотрудника) VALUES (11, 1);
            """);
        var prefs = new CatalogPreferences(null, CatalogGrouping.None, documentDateFilter: filter);
        Assert.Equal(CatalogWriteOutcome.Completed, (await new SqlCatalogStore(db).SavePreferencesAsync(prefs, null, default)).Outcome);
        return prefs;
    }

    public enum Fault { None, LostResponse, ReceiptFailure, ChangedGrouping, InvalidFlag }
    private sealed class Boundary(Fixture inner) : ITransactionalDatabaseExecutor, INonQueryDatabaseExecutor
    {
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        internal int Calls, Receipts;
        internal Fault Failure;
        internal CancellationTokenSource? CancelAfterRpc;
        public Task<IReadOnlyList<T>> WriteAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
            => throw new InvalidOperationException("Original resolve cannot introduce a client write/transaction.");
        public Task<IReadOnlyList<T>> QueryAsync<T>(string name, string sql, object? parameters, CancellationToken token, CommandType type = CommandType.Text)
        {
            Assert.True(name is "Catalog.OriginalReadContext" or "Catalog.Session");
            Assert.DoesNotContain("UPDATE", sql, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain("INSERT", sql, StringComparison.OrdinalIgnoreCase);
            if (name == "Catalog.Session") { Receipts++; Assert.False(token.IsCancellationRequested); if (Failure == Fault.ReceiptFailure) throw new DatabaseFailureException(DatabaseFailureKind.Execution, Guid.NewGuid(), false); }
            return inner.QueryAsync<T>(name, sql, parameters, token, type);
        }
        public async Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string name, string procedure, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        {
            Assert.Equal("Catalog.Resolve", name); Assert.Equal("sp_DocFullPath", procedure); Calls++; Parameters = parameters;
            var result = await inner.ExecuteProcedureAsync(name, procedure, parameters, token);
            if (Failure == Fault.LostResponse) throw new DatabaseNonQueryException(new(DatabaseFailureKind.Execution, Guid.NewGuid(), true), []);
            if (Failure == Fault.ChangedGrouping) await inner.ExecuteAsync("""
                UPDATE dbo.vwНастройки SET ПорядокГруппировки = 'T';
                """);
            if (Failure == Fault.InvalidFlag)
                result = new(result.OperationId, result.AffectedRows, [.. result.Outputs.Select(x => x.Name == "@ValidKod" ? new DatabaseParameterObservation(x.Name, 1) : x)]);
            CancelAfterRpc?.Cancel(); return result;
        }
    }
}
