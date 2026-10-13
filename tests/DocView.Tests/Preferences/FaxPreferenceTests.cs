using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class FaxPreferenceTests
{
    [Fact]
    public async Task Original_two_fields_read_null_defaults_but_missing_mapping_never_initializes_row()
    {
        var db = new Boundary(); var store = new SqlFaxPreferenceStore(db);
        Assert.Equal(new FaxPreferences(), await store.ReadAsync(default));
        Assert.Equal("""
            SELECT TOP 1 ФаксыВходящиеТолькоНеСохранённые AS IncomingUnsavedOnly,
            ФаксыОтправленныеТолькоНеСохранённые AS OutgoingUnsavedOnly
            FROM vwНастройки
            """, db.Sql);
        db.NoRows = true; await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReadAsync(default)); Assert.Equal(0, db.Writes);
    }
    [Fact]
    public async Task Changed_fields_only_are_parameterized_original_bits_without_other_settings_writes()
    {
        var db = new Boundary(); var store = new SqlFaxPreferenceStore(db); var original = new FaxPreferences();
        Assert.True(await store.SaveAsync(original, original, default)); Assert.Equal(0, db.Writes);
        Assert.True(await store.SaveAsync(original, original with { OutgoingUnsavedOnly = true }, default));
        Assert.Equal("UPDATE vwНастройки SET ФаксыОтправленныеТолькоНеСохранённые = @OutgoingUnsavedOnly", db.Sql);
        var parameter = Assert.Single(db.Parameters); Assert.Equal(SqlDbType.Bit, parameter.Type); Assert.Equal(true, parameter.Value);
        await store.SaveAsync(original, new(false, true), default); Assert.Equal(2, db.Parameters.Length);
        Assert.DoesNotContain("sp_", db.Sql); Assert.DoesNotContain("BEGIN", db.Sql); Assert.DoesNotContain("КодЛица", db.Sql);
    }
    [Theory]
    [InlineData(0)] [InlineData(-1)]
    public async Task Unknown_or_absent_update_is_not_confirmed(int rows)
    {
        var db = new Boundary { Rows = rows }; var store = new SqlFaxPreferenceStore(db);
        if (rows == 0) Assert.False(await store.SaveAsync(new(), new(false), default));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(new(), new(false), default));
        Assert.Equal(1, db.Writes);
    }
    [Fact]
    public async Task Unknown_outcome_retains_confirmed_state_blocks_retry_and_explicit_read_unlocks_owner()
    {
        var store = new Store(); await using var model = new FaxSettingsViewModel(store, NullLogger.Instance); await model.ReloadAsync();
        var original = model.Current; int changes = 0; model.Changed += (_, _) => changes++;
        Assert.True(await model.SaveAsync(original!)); Assert.Equal(0, store.Writes);
        store.Fail = true; Assert.False(await model.SaveAsync(new(false))); Assert.True(model.RequiresReload); Assert.Equal(original, model.Current);
        Assert.DoesNotContain("private", model.Issue); Assert.False(await model.SaveAsync(new(false))); Assert.Equal(1, store.Writes); Assert.Equal(0, changes);
        store.Fail = false; await model.ReloadAsync(); Assert.False(model.RequiresReload); Assert.True(await model.SaveAsync(new(false)));
        Assert.Equal(new(false), model.Current); Assert.Equal(2, store.Writes); Assert.Equal(2, changes);
    }
    [Fact]
    public async Task Duplicate_save_is_rejected_shutdown_cancels_and_joins_own_request_without_second_update()
    {
        var store = new Store { Pending = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var model = new FaxSettingsViewModel(store, NullLogger.Instance); await model.ReloadAsync();
        var save = model.SaveAsync(new(false)); await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(await model.SaveAsync(new(false, true))); await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(await save); Assert.Equal(1, store.Writes); Assert.Equal(new(), model.Current); Assert.False(await model.SaveAsync(new(false)));
    }
    [Fact]
    public async Task Explicit_demo_boundary_is_independent_from_native_and_language_owner_drains_fax_model()
    {
        var language = new OperatorLanguageViewModel(new SimulatedOperatorLanguageStore(), NullLogger.Instance);
        Assert.NotNull(language.FaxSettings); await language.FaxSettings.ReloadAsync();
        Assert.True(await language.FaxSettings.SaveAsync(new(false, true))); await language.DisposeAsync();
        Assert.False(await language.FaxSettings.SaveAsync(new()));
        var independent = new SimulatedFaxPreferenceStore(); Assert.Equal(new(), await independent.ReadAsync(default));
    }
    private sealed class Store : IFaxPreferenceStore
    {
        internal int Writes; internal bool Fail; internal TaskCompletionSource? Pending;
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<FaxPreferences> ReadAsync(CancellationToken token) => Task.FromResult(new FaxPreferences());
        public async Task<bool> SaveAsync(FaxPreferences before, FaxPreferences value, CancellationToken token)
        { Writes++; Entered.TrySetResult(); if (Pending is not null) await Pending.Task.WaitAsync(token); if (Fail) throw new IOException("private"); return true; }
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
