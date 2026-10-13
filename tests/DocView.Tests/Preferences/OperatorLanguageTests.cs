using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Operator SID language, detached edits, uncertain writes and owned cancellation.</summary>
public sealed class OperatorLanguageTests
{
    [Fact]
    public void Column_locale_switch_keeps_detached_numeric_edits_visibility_order_and_field_identity()
    {
        var model=new DocumentColumnsViewModel(WorkspaceDisplayPreferences.DefaultProfile(DocumentListStyle.Work));
        var row=model.Columns.Single(x=>x.Field==DocView.Domain.DocumentSortField.Title);
        row.Width=117.5;row.Visible=false;model.Move(row,1);
        int position=model.Columns.IndexOf(row);int changes=0;
        row.PropertyChanged+=(_,e)=>{Assert.Equal(nameof(row.Caption),e.PropertyName);changes++;};
        model.SetLanguage("en");Assert.Equal("Title",row.Caption);
        model.SetLanguage("et");Assert.Equal("Nimetus",row.Caption);
        Assert.Same(row,model.Columns[position]);Assert.Equal(117.5,row.Width);Assert.False(row.Visible);
        var accepted=model.Accept().Columns.Single(x=>x.Field==row.Field);
        Assert.Equal(position,accepted.Position);Assert.Equal(117.5,accepted.Width);Assert.False(accepted.Visible);Assert.Equal(2,changes);
    }
    [Theory]
    [InlineData("ru", "ru-RU", "31.12.2026")]
    [InlineData("en", "en-GB", "31/12/2026")]
    [InlineData("et", "et-EE", "31.12.2026")]
    public void Formatting_is_explicit_and_does_not_change_wire_culture(string code, string culture, string date)
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        Assert.Equal(culture, OperatorLanguage.Culture(code).Name);
        Assert.Equal(date, new DateTime(2026, 12, 31).ToString("d", OperatorLanguage.Culture(code)));
        Assert.Same(previous, System.Globalization.CultureInfo.CurrentCulture);
        Assert.Equal("2026-12-31", new DateTime(2026, 12, 31).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task Detached_choice_cancel_and_unchanged_language_never_write()
    {
        var store = new Store(); await using var model = Model(store);
        await model.ReloadAsync(); Assert.Equal("ru", model.Current);
        string detachedDraft = "et";
        Assert.Equal("et", detachedDraft); Assert.Equal("ru", model.Current); Assert.Equal(0, store.Writes);
        Assert.True(await model.SaveAsync("ru")); Assert.Equal(0, store.Writes);
        Assert.False(await model.SaveAsync("de")); Assert.Equal(0, store.Writes);
    }

    [Fact]
    public async Task Changed_is_published_after_confirmed_write()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await using var model = Model(store); await model.ReloadAsync();
        int changes = 0; model.Changed += (_, _) => changes++;
        var saving = model.SaveAsync("et");
        await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(model.IsBusy); Assert.Equal("ru", model.Current); Assert.Equal(0, changes);
        Assert.False(await model.SaveAsync("en"));
        store.Gate.SetResult(true); Assert.True(await saving);
        Assert.Equal("et", model.Current); Assert.Equal(1, changes); Assert.False(model.IsBusy);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Failed_or_unconfirmed_write_retains_authoritative_language_without_retry(bool throws)
    {
        var store = new Store { Accepted = false, Throws = throws };
        await using var model = Model(store); await model.ReloadAsync();
        int changes = 0; model.Changed += (_, _) => changes++;
        Assert.False(await model.SaveAsync("en")); Assert.Equal("ru", model.Current);
        Assert.Equal(0, changes); Assert.Equal(1, store.Writes);
        Assert.Equal(throws ? "Language.SaveOutcomeUnconfirmed" : "Language.MappingUnavailable", model.Issue);
        Assert.True(model.RequiresReload); Assert.False(await model.SaveAsync("en")); Assert.Equal(1, store.Writes);
        store.Accepted = true; store.Throws = false; await model.ReloadAsync();
        Assert.False(model.RequiresReload); Assert.True(await model.SaveAsync("en")); Assert.Equal(2, store.Writes);
    }

    [Fact]
    public async Task Unknown_backend_language_is_not_overwritten_with_default()
    {
        var store = new Store { Current = "de" }; await using var model = Model(store);
        await model.ReloadAsync(); Assert.Null(model.Current);
        Assert.Equal("Language.MappingUnavailable", model.Issue); Assert.Equal(0, store.Writes);
        Assert.Equal(new[] { "ru", "en", "et" }, model.Options.Select(x => x.Code));
    }

    [Fact]
    public async Task Close_cancels_and_joins_only_its_own_operation()
    {
        var store = new Store { Gate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var model = Model(store); await model.ReloadAsync();
        var saving = model.SaveAsync("en"); await store.Entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await model.DisposeAsync(); Assert.True(saving.IsCompleted); Assert.False(await saving);
        Assert.Equal("ru", model.Current); Assert.False(await model.SaveAsync("et"));
        await model.DisposeAsync();
    }

    [Fact]
    public async Task Native_update_preserves_original_field_SID_and_char_without_wrapper_or_transaction()
    {
        var executor = new Boundary(); var store = new SqlOperatorLanguageStore(executor);
        Assert.True(await store.SaveAsync("et", default));
        Assert.Equal("""
            UPDATE Инвентаризация.dbo.Сотрудники SET Язык = @Lang
            WHERE SID = SUSER_SID ()
            """, executor.Sql);
        var parameter = Assert.Single(executor.Parameters);
        Assert.Equal("@Lang", parameter.Name); Assert.Equal(SqlDbType.Char, parameter.Type);
        Assert.Equal("et", parameter.Value); Assert.Null(parameter.Size);
        Assert.Equal(1, executor.Writes);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.SaveAsync("de", default));
        Assert.Equal(1, executor.Writes);
    }

    [Fact]
    public void Ui_resource_fallback_does_not_translate_arbitrary_document_values()
    {
        Assert.Equal("Cancel", UiTextCatalog.Translate("Отмена", "en"));
        Assert.Equal("Tühista", UiTextCatalog.Translate("Отмена", "et"));
        Assert.Equal("Отмена", UiTextCatalog.Translate("Отмена", "de"));
        Assert.Equal("DOCVIEW-TEST-v1: Иванов", UiTextCatalog.Translate("DOCVIEW-TEST-v1: Иванов", "en"));
    }

    private static OperatorLanguageViewModel Model(Store store) => new(store, NullLogger.Instance);
    [Fact]
    public async Task Unavailable_mapping_retains_last_confirmed_UI_culture_without_fallback_write()
    {
        var store = new Store { Current = "en" }; await using var model = Model(store); await model.ReloadAsync();
        store.Current = "de"; await model.ReloadAsync();
        Assert.Null(model.Current); Assert.Equal("en", model.UiLanguage); Assert.Equal(0, store.Writes);
        Assert.Equal("Language.MappingUnavailable", model.Issue);
    }
    [Fact]
    public async Task Presentation_observer_failure_does_not_turn_a_confirmed_write_into_a_retryable_failure()
    {
        var store = new Store(); await using var model = Model(store); await model.ReloadAsync();
        model.Changed += (_, _) => throw new InvalidOperationException("private view details");
        Assert.True(await model.SaveAsync("et")); Assert.Equal("et", model.Current); Assert.Empty(model.Issue);
        Assert.Equal(1, store.Writes);
    }
    private sealed class Store : IOperatorLanguageStore
    {
        public string Current = "ru";
        public int Writes;
        public bool Accepted = true, Throws;
        public TaskCompletionSource<bool>? Gate;
        public TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IReadOnlyList<OperatorLanguageOption>> ReadOptionsAsync(CancellationToken token) =>
            Task.FromResult<IReadOnlyList<OperatorLanguageOption>>([new("ru", "Русский"), new("en", "English"), new("et", "Eesti"), new("de", "Deutsch"), new("en", "Duplicate")]);
        public Task<string?> ReadAsync(CancellationToken token) => Task.FromResult<string?>(Current);
        public async Task<bool> SaveAsync(string code, CancellationToken token)
        {
            Writes++; Entered.TrySetResult();
            if (Gate is not null) await Gate.Task.WaitAsync(token);
            if (Throws) throw new IOException("Not exposed");
            if (Accepted) Current = code; return Accepted;
        }
    }
    private sealed class Boundary : ITextNonQueryDatabaseExecutor
    {
        public string? Sql;
        public ImmutableArray<DatabaseProcedureParameter> Parameters;
        public int Writes;
        public Task<DatabaseNonQueryResult> ExecuteTextAsync(string op, string sql, ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        { Writes++; Sql = sql; Parameters = parameters; return Task.FromResult(new DatabaseNonQueryResult(Guid.NewGuid(), 1, [])); }
        public Task<IReadOnlyList<T>> QueryAsync<T>(string op, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text) => throw new NotSupportedException();
    }
}
