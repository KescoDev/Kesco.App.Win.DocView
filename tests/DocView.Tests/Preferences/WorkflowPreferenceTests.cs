using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using DocView.Simulation;

namespace DocView.Tests;

public sealed class WorkflowPreferenceTests
{
    [Fact]
    public async Task Existing_operator_read_preserves_source_defaults_and_never_creates_a_mapping()
    {
        var db = new Boundary(); var store = new SqlWorkflowPreferenceStore(db);
        Assert.Equal(new WorkflowPreferences(), await store.ReadAsync(default)); SqlTokenAssert.EndsWith(" FROM vwНастройки", db.Sql);
        Assert.Contains("ИскатьНесколькоДокументовПоШтрихкоду", db.Sql); Assert.Contains("ЛичныеСпискиРассылкиПоказыватьПервыми", db.Sql);
        db.NoRows = true; await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReadAsync(default)); Assert.Equal(0, db.Writes);
    }
    [Fact]
    public async Task Folder_sentinel_never_assigns_a_null_cadence_or_rewrites_unrelated_settings()
    {
        var db = new Boundary(); var store = new SqlWorkflowPreferenceStore(db); var original = new WorkflowPreferences(FolderRefreshMinutes: 5);
        Assert.True(await store.SaveAsync(original, original with { FolderRefreshMinutes = null }, default)); Assert.Equal(0, db.Writes);
        Assert.True(await store.SaveAsync(original, original with { BarcodeMultipleDocuments = false, FolderRefreshMinutes = null }, default));
        Assert.Equal("UPDATE vwНастройки SET ИскатьНесколькоДокументовПоШтрихкоду = @BarcodeMultipleDocuments", db.Sql);
        Assert.Equal(SqlDbType.Bit, Assert.Single(db.Parameters).Type);
        await store.SaveAsync(original, original with { FolderRefreshMinutes = 0 }, default);
        Assert.Equal(SqlDbType.TinyInt, Assert.Single(db.Parameters).Type); Assert.Equal((byte)0, db.Parameters[0].Value);
        await store.SaveAsync(original, original with { PersonPrinter = "Synthetic printer" }, default);
        Assert.Equal(SqlDbType.VarChar, Assert.Single(db.Parameters).Type); Assert.Equal("UPDATE vwНастройки SET Принтер = @PersonPrinter", db.Sql);
    }
    [Theory]
    [InlineData(0)] [InlineData(-1)]
    public async Task Unknown_update_cardinality_is_not_success(int rows)
    {
        var store = new SqlWorkflowPreferenceStore(new Boundary { Rows = rows });
        if (rows == 0) Assert.False(await store.SaveAsync(new(), new(ShowNews: true), default));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(new(), new(ShowNews: true), default));
    }
    [Fact]
    public async Task Local_barcode_person_defaults_import_without_starting_any_consumer_and_roundtrip()
    {
        var missing = new LegacyWorkspaceLayout(null, null, null, null, null, null).Import();
        Assert.True(missing.Layout.PersonMessage); Assert.False(missing.Layout.CatchBarcode);
        var imported = new LegacyWorkspaceLayout(null, null, null, null, null, null) { PersonMessage = false, CatchBarcode = true }.Import();
        Assert.False(imported.Layout.PersonMessage); Assert.True(imported.Layout.CatchBarcode);
        string path = Path.Combine(Path.GetTempPath(), "DocView-B19-local-workflow-" + Guid.NewGuid().ToString("N") + ".json");
        try { var store = new DocView.Infrastructure.JsonWorkspaceDisplayStore(path); await store.WriteAsync(imported, default);
            Assert.Equal(imported.Layout, (await store.ReadAsync(default)).Layout); }
        finally { File.Delete(path); }
    }
    [Fact]
    public async Task Explicit_demo_preserves_sentinel_cadence_and_rejects_invalid_printer_before_any_write()
    {
        var store = new SimulatedWorkflowPreferenceStore(); var original = await store.ReadAsync(default);
        await store.SaveAsync(original, original with { FolderRefreshMinutes = 10 }, default);
        await store.SaveAsync(original, original with { FolderRefreshMinutes = null, ShowNews = true }, default);
        Assert.Equal((byte)10, (await store.ReadAsync(default)).FolderRefreshMinutes);
        Assert.Throws<InvalidDataException>(() => new WorkflowPreferences(PersonPrinter: "bad\nname").Validate());
        Assert.Throws<InvalidDataException>(() => new WorkflowPreferences(PersonPrinter: new string('a', 513)).Validate());
    }
    private sealed class Boundary : ITextNonQueryDatabaseExecutor
    {
        internal string Sql = ""; internal int Writes, Rows = 1; internal bool NoRows; internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<DatabaseNonQueryResult> ExecuteTextAsync(string op, string sql, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        { Sql = sql; Parameters = parameters; Writes++; return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), Rows, [])); }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string op, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        { Sql = sql; Assert.Equal(CommandType.Text, commandType); Assert.Null(parameters); return Task.FromResult<IReadOnlyList<T>>(NoRows ? [] : [(T)Activator.CreateInstance(typeof(T), true)!]); }
    }
}
