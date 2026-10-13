using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Original settings targets, detached edits and owned uncertain-outcome handling.</summary>
public sealed class MessageSettingsTests
{
    [Fact]
    public async Task Missing_mapping_does_not_initialize_or_write_defaults_and_null_fields_use_legacy_defaults()
    {
        var executor = new Boundary(); var store = new SqlMessagePreferenceStore(executor);
        Assert.Equal(new MessagePreferences(), await store.ReadAsync(default));
        SqlTokenAssert.EndsWith(" FROM vwНастройки", executor.Sql); SqlTokenAssert.StartsWith("SELECT TOP 1 ", executor.Sql);
        Assert.DoesNotContain("sp_", executor.Sql); Assert.Equal(0, executor.Writes);
        executor.NoRows = true; await Assert.ThrowsAsync<InvalidOperationException>(() => store.ReadAsync(default));
        Assert.Equal(0, executor.Writes);
    }
    [Fact]
    public async Task Changed_fields_only_match_original_targets_and_parameter_types_without_new_workflow()
    {
        var executor = new Boundary(); var store = new SqlMessagePreferenceStore(executor);
        var original = new MessagePreferences();
        Assert.True(await store.SaveAsync(original, original, default)); Assert.Equal(0, executor.Writes);
        Assert.True(await store.SaveAsync(original, original with { ReadTimeout = 0, GotoNext = false }, default));
        SqlTokenAssert.Equal("""
            UPDATE vwНастройки SET ВремяОтметкиПрочтения = @ReadTimeout,
            ПереходНаСледующийПриОтправкеСообщения = @GotoNext
            """, executor.Sql);
        Assert.Collection(executor.Parameters,
            x => { Assert.Equal("@ReadTimeout", x.Name); Assert.Equal(SqlDbType.Int, x.Type); Assert.Equal(0, x.Value); },
            x => { Assert.Equal("@GotoNext", x.Name); Assert.Equal(SqlDbType.Bit, x.Type); Assert.Equal(false, x.Value); });
        Assert.All(executor.Parameters, x => Assert.Equal(ParameterDirection.Input, x.Direction));
        Assert.Equal(1, executor.Writes);
        await store.SaveAsync(original, original with { ReadOnEndWork = 1 }, default);
        Assert.Equal(SqlDbType.TinyInt, Assert.Single(executor.Parameters).Type);
        Assert.DoesNotContain("КодЛица", executor.Sql); Assert.DoesNotContain("BEGIN", executor.Sql);
    }
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Absent_or_unconfirmed_cardinality_is_not_a_confirmed_preference_change(int rows)
    {
        var executor = new Boundary { Rows = rows }; var store = new SqlMessagePreferenceStore(executor);
        if (rows == 0) Assert.False(await store.SaveAsync(new(), new(ReadTimeout: 0), default));
        else await Assert.ThrowsAsync<InvalidOperationException>(() => store.SaveAsync(new(), new(ReadTimeout: 0), default));
        Assert.Equal(1, executor.Writes);
    }
    [Fact]
    public async Task Detached_defaults_cancel_and_noop_do_not_write_and_uncertain_save_requires_explicit_reread()
    {
        var store = new Store { Current = new(ReadTimeout: 7000, DeleteConfirm: false) };
        await using var model = new MessageSettingsViewModel(store, NullLogger.Instance); await model.ReloadAsync();
        var draft = model.Current! with { ReadTimeout = 5000 }; Assert.Equal(0, store.Writes); Assert.Equal(7000, model.Current.ReadTimeout);
        Assert.True(await model.SaveAsync(model.Current)); Assert.Equal(0, store.Writes);
        store.Fail = true; Assert.False(await model.SaveAsync(draft)); Assert.True(model.RequiresReload);
        Assert.Equal(7000, model.Current.ReadTimeout); Assert.DoesNotContain("private", model.Issue);
        Assert.False(await model.SaveAsync(draft)); Assert.Equal(1, store.Writes);
        store.Fail = false; await model.ReloadAsync(); Assert.False(model.RequiresReload);
        Assert.True(await model.SaveAsync(draft)); Assert.Equal(2, store.Writes); Assert.False(model.Current.DeleteConfirm);
    }
    [Fact]
    public async Task Duplicate_is_rejected_and_close_joins_the_accepted_operation_without_a_second_write()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var model = new MessageSettingsViewModel(store, NullLogger.Instance); await model.ReloadAsync();
        var saving = model.SaveAsync(new(ReadTimeout: 0)); await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(await model.SaveAsync(new(ReadTimeout: 1000))); Assert.True(model.IsBusy);
        await model.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); Assert.False(await saving);
        Assert.Equal(1, store.Writes); Assert.Equal(5000, model.Current!.ReadTimeout);
    }
    private sealed class Store : IMessagePreferenceStore
    {
        internal MessagePreferences Current = new(); internal int Writes; internal bool Fail;
        internal TaskCompletionSource? Gate;
        internal TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<MessagePreferences> ReadAsync(CancellationToken token) => Task.FromResult(Current);
        public async Task<bool> SaveAsync(MessagePreferences original, MessagePreferences next, CancellationToken token)
        {
            Writes++; Entered.TrySetResult(); if (Gate is not null) await Gate.Task.WaitAsync(token);
            if (Fail) throw new IOException("private provider details"); Current = next; return true;
        }
    }
    private sealed class Boundary : ITextNonQueryDatabaseExecutor
    {
        internal string Sql = ""; internal int Writes, Rows = 1; internal bool NoRows;
        internal ImmutableArray<DatabaseProcedureParameter> Parameters;
        public Task<DatabaseNonQueryResult> ExecuteTextAsync(string op, string sql, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        { Writes++; Sql = sql; Parameters = parameters; return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), Rows, [])); }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string op, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        {
            Assert.Equal(CommandType.Text, commandType); Assert.Null(parameters); Sql = sql;
            return Task.FromResult<IReadOnlyList<T>>(NoRows ? [] : [(T)Activator.CreateInstance(typeof(T), true)!]);
        }
    }
}
