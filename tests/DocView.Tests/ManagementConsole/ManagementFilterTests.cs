using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class ManagementFilterTests
{
    private static readonly Guid ConnectionA = Guid.Parse("aab16d19-1cc9-45ac-9209-ce495af2cdf5");
    private static readonly Guid ConnectionB = Guid.Parse("fab16d19-1cc9-45ac-9209-ce495af2cdf5");
    private static ManagementEvent Sql(int sequence, string outcome = "Success", double? duration = 501,
        Guid? connection = null, string text = "exec [dbo].[sp_Документ]", string level = "Information", Guid? command = null,
        string ds = "DS_doc", long? start = null) => new(sequence, DateTimeOffset.UtcNow, level, 3101, "SQL", "Read", null, "SQL observation",
        new Dictionary<string, string> { ["CommandId"] = (command ?? Guid.NewGuid()).ToString(), ["DatabaseKey"] = ds,
            ["ConnectionIdentity"] = (connection ?? ConnectionA).ToString(), ["ConnectionStatus"] = "Known", ["ConnectionServer"] = "Synthetic",
            ["ConnectionDatabase"] = "Документы", ["ConnectionString"] = "Server=Synthetic;Database=Документы;Password=synthetic-only-connection",
            ["Outcome"] = outcome, ["ElapsedMs"] = duration?.ToString("R", CultureInfo.InvariantCulture) ?? "",
            ["SafeCommand"] = text, ["StartTick"] = start?.ToString(CultureInfo.InvariantCulture) ?? "", ["Frequency"] = Stopwatch.Frequency.ToString(CultureInfo.InvariantCulture) });
    private static ManagementEvent Event(int sequence, string level, string outcome = "", string component = "UI")
        => new(sequence, DateTimeOffset.UtcNow, level, 123, component, "Read", null, "Witness",
            new Dictionary<string, string> { ["Outcome"] = outcome });

    [Theory]
    [InlineData(ManagementPreset.Brief)] [InlineData(ManagementPreset.Normal)]
    [InlineData(ManagementPreset.Detailed)] [InlineData(ManagementPreset.All)]
    public void ErrorsAndTypedFailuresSurviveEveryPresentationWithoutAdmittingCancelledOrUnselectedSource(ManagementPreset format)
    {
        var view = new ManagementView(); view.Add([Event(1, "Verbose"), Event(2, "Debug"), Event(3, "Information"), Event(4, "Warning"),
            Event(5, "Error"), Event(6, "Critical"), Event(7, "Fatal"), Sql(8, "Error", level: "Debug"), Sql(9, "Timeout", level: "Verbose"), Sql(10, "Cancelled")]);
        view.Apply(new() { Importance = ManagementImportance.Errors, Presentation = format });
        Assert.Equal(new long[] { 5, 6, 7, 8, 9 }, view.Rows().Select(x => x.Sequence));
        view.Apply(view.Filters with { Source = ManagementSource.Sql }); Assert.Equal(new long[] { 8, 9 }, view.Rows().Select(x => x.Sequence));
        view.Apply(view.Filters with { Importance = ManagementImportance.WarningsAndErrors }); Assert.Equal(2, view.Rows().Length);
        view.ApplyQuick(ManagementQuickFilter.WarningsAndErrors); Assert.Contains(view.Rows(), x => x.Sequence == 4);
        view.ApplyQuick(ManagementQuickFilter.AllEvents); Assert.Equal(10, view.Rows().Length);
    }

    [Fact]
    public void SqlIntersectionIsExactAndMissingMetricIsCountedRatherThanZero()
    {
        var view = new ManagementView(); view.Add([Sql(1, "Error", 500), Sql(2, "Error", 500.1), Sql(3, "Error", 501, ConnectionB),
            Sql(4, "Success", 501), Sql(5, "Timeout", null), Sql(6, "Error", 501, text: "SELECT 1"), Event(7, "Error"), Sql(8, "Cancelled", 600)]);
        view.Apply(new() { Importance = ManagementImportance.Errors, ConnectionIds = ["DS_doc/" + ConnectionA.ToString("N")],
            DurationGreaterThan = 500, SqlText = "[dbo].[sp_Документ]", Presentation = ManagementPreset.All });
        Assert.Equal(ManagementSource.Sql, view.Filters.Source);
        var result = view.Project(); Assert.Equal(2, Assert.Single(result.Rows).Sequence); Assert.Equal(1, result.MissingDuration);
        view.SelectSource(ManagementSource.All); Assert.False(view.Filters.HasSqlConditions); Assert.Contains(view.Rows(), x => x.Sequence == 7);
        view.Apply(new() { ConnectionIds = ["DS_doc/" + ConnectionA.ToString("N"), "DS_doc/" + ConnectionB.ToString("N")], Presentation = ManagementPreset.All });
        Assert.Equal(7, view.Rows().Length);
    }

    [Fact]
    public void SqlSearchUsesOnlyActualSqlAndEntireAvailableUnicodeMultilinePayload()
    {
        string longQuery = new('Ж', 512); string sql = """
            SELECT [dbo].[Функция](1);
            
            """ + longQuery;
        var second = Sql(2, text: "SELECT 2") with { Properties = new Dictionary<string, string>(Sql(2).Properties)
            { ["SafeCommand"] = "SELECT 2", ["ExceptionMessage"] = longQuery, ["ParameterValues"] = longQuery, ["ConnectionString"] = longQuery } };
        var view = new ManagementView(); view.Add([Sql(1, text: sql), second, Sql(3, text: "[TEXT_UNAVAILABLE]")]);
        view.Apply(new() { SqlText = longQuery, Presentation = ManagementPreset.All }); Assert.Equal(1, Assert.Single(view.Rows()).Sequence);
        view.Apply(view.Filters with { SqlText = "[DBO].[функция](1);\n" }); Assert.Equal(1, Assert.Single(view.Rows()).Sequence);
        view.Apply(view.Filters with { SqlText = "TEXT_UNAVAILABLE" }); Assert.Empty(view.Rows());
        var original = view.Filters; Assert.Throws<ArgumentException>(() => view.Apply(original with { SqlText = new string('x', ManagementFilters.MaximumQueryLength + 1) })); Assert.Same(original, view.Filters);
    }

    [Fact]
    public async Task ActiveElapsedIsMonotonicFreezeIsStableAndTerminalSupersedesStartEvenOnReadbackReorder()
    {
        var view = new ManagementView(); Guid first = Guid.NewGuid(), second = Guid.NewGuid(); long start = Stopwatch.GetTimestamp() - Stopwatch.Frequency;
        var initial = Sql(1, "Active", null, command: first, start: start); view.Add([initial, Sql(2, "Active", null, command: second, start: start)]);
        view.Apply(new() { Source = ManagementSource.Sql, State = ManagementExecutionState.Active, DurationGreaterThan = 500, Presentation = ManagementPreset.All });
        Assert.Equal(2, view.Rows().Length); view.TogglePause(); string elapsed = ManagementView.Field(view.Rows()[0], "ElapsedMs");
        view.Add([Sql(3, "Success", 1100, command: first)]); await Task.Delay(30);
        Assert.Equal(elapsed, ManagementView.Field(view.Rows()[0], "ElapsedMs")); Assert.Equal(3, view.Count);
        view.TogglePause(); Assert.Equal(second.ToString(), ManagementView.Field(Assert.Single(view.Rows()), "CommandId"));
        view.Add([initial with { Readback = true }]); Assert.Single(view.Rows());
        view.Apply(view.Filters with { State = ManagementExecutionState.Completed }); Assert.Equal(first.ToString(), ManagementView.Field(Assert.Single(view.Rows()), "CommandId"));
        var saved = new ManagementView(); saved.Add([initial with { Readback = true }]); saved.Apply(new() { State = ManagementExecutionState.Active, DurationGreaterThan = 500 });
        Assert.Empty(saved.Rows()); Assert.Equal(1, saved.Project().MissingDuration);
    }

    [Fact]
    public void ComponentsAreOrConditionsFoldAfterSearchAndFrozenBufferRemainsBounded()
    {
        var view = new ManagementView(); var first = Event(1, "Error") with { Properties = new Dictionary<string, string> { ["Payload"] = "first" } };
        view.Add([first, first with { Sequence = 2, Properties = new Dictionary<string, string> { ["Payload"] = "second" } }, Event(3, "Error", component: "Files")]);
        view.Apply(new() { Source = ManagementSource.Components, ComponentIds = [ManagementFilters.ComponentId("UI"), ManagementFilters.ComponentId("Files")], Presentation = ManagementPreset.Brief, Search = "first" });
        Assert.Equal(1, Assert.Single(view.Rows()).Sequence); Assert.Equal("1", ManagementView.Field(view.Rows()[0], "RepeatCount"));
        view.Apply(view.Filters with { Search = "" }); Assert.Equal(2, view.Rows().Length); Assert.Equal(1, view.Project().Folded);
        view.TogglePause(); view.Add(Enumerable.Range(4, 5000).Select(i => Event(i, "Information"))); Assert.Equal(4096, view.Count); Assert.Equal(907, view.Retired); Assert.Equal(2, view.Rows().Length);
        view.TogglePause(); Assert.Empty(view.Rows());
    }

    [Fact]
    public void AllQuickSetsReplaceStaleConditionsAndDraftAndResetAreAtomic()
    {
        var view = new ManagementView();
        foreach (var quick in Enum.GetValues<ManagementQuickFilter>().Where(x => x != ManagementQuickFilter.Custom))
        {
            view.Apply(new() { ConnectionSearch = "old", Search = "old", SqlText = "old", DatabaseKeys = ["DS_buh"], OperationId = Guid.NewGuid(), Since = DateTimeOffset.UtcNow, Until = DateTimeOffset.UtcNow.AddMinutes(1) });
            view.ApplyQuick(quick, 333.3); Assert.Equal(quick, view.Filters.Quick);
            Assert.Equal("", view.Filters.Search); Assert.Equal("", view.Filters.SqlText); Assert.Equal("", view.Filters.ConnectionSearch); Assert.Empty(view.Filters.DatabaseKeys);
            Assert.Null(view.Filters.OperationId); Assert.Null(view.Filters.Since); Assert.Null(view.Filters.Until);
            if (quick == ManagementQuickFilter.SlowSql) { Assert.Equal(333.3, view.MinimumDuration); Assert.Equal(ManagementExecutionState.Completed, view.Filters.State); }
            else Assert.Null(view.MinimumDuration);
        }
        var applied = view.Filters; var draft = view.BeginDraft(); draft.Value = applied with { Search = "new" }; Assert.Same(applied, view.Filters);
        draft.Commit(view); Assert.Equal("new", view.Search); Assert.Equal(ManagementQuickFilter.Custom, view.Filters.Quick);
        var before = view.Filters; draft.Value = before with { DurationGreaterThan = double.NaN }; Assert.Throws<ArgumentException>(() => draft.Commit(view)); Assert.Same(before, view.Filters);
        view.Preset = ManagementPreset.Brief; view.ResetFilters(); Assert.Equal(ManagementSource.All, view.Filters.Source); Assert.Equal(ManagementPreset.Brief, view.Preset); Assert.Equal(ManagementImportance.All, view.Filters.Importance);
        view.Apply(new() { SqlText = "retain", DurationGreaterThan = 0, Importance = ManagementImportance.Errors }); view.Preset = ManagementPreset.SqlOnly;
        Assert.Equal("retain", view.Filters.SqlText); Assert.Equal(0, view.MinimumDuration); Assert.Equal(ManagementImportance.Errors, view.Filters.Importance);
        view.ApplyQuick(ManagementQuickFilter.SqlErrors); view.BeginDraft().Commit(view); Assert.Equal(ManagementQuickFilter.SqlErrors, view.Filters.Quick);
    }

    [Fact]
    public void SqlConnectFailuresAreTypedSourceMembersWithoutInventedCommandTextIdentityOrTiming()
    {
        var diagnostic = new ManagementEvent(1, DateTimeOffset.UtcNow, "Debug", 1095, "SQL", "Open", null, "Typed failure",
            new Dictionary<string, string> { ["DatabaseKey"] = "DS_doc", ["FailureKind"] = "Authentication", ["CommandType"] = "Text" });
        var view = new ManagementView(); view.Add([diagnostic, diagnostic with { Sequence = 2, Timestamp = diagnostic.Timestamp.AddTicks(1) }, Event(3, "Error")]);
        view.ApplyQuick(ManagementQuickFilter.SqlErrors); Assert.Equal(2, view.Rows().Length); Assert.All(view.Rows(), x => Assert.False(ManagementView.IsSqlCommand(x)));
        Assert.Equal("NotProvided", Assert.Single(view.Connections()).Status);
        view.Apply(view.Filters with { DurationGreaterThan = 0 }); Assert.Empty(view.Rows()); Assert.Equal(2, view.Project().MissingDuration);
        view.Apply(view.Filters with { DurationGreaterThan = null, SqlText = "Typed failure" }); Assert.Empty(view.Rows());
        view.ApplyQuick(ManagementQuickFilter.AllErrors); Assert.Equal(3, view.Rows().Length);
    }

    [Fact]
    public void OperationTimeSearchAndComponentsAreIndependentAndLiveReadbackAgreeOnAvailableFields()
    {
        Guid selected = Guid.NewGuid(), other = Guid.NewGuid(); DateTimeOffset boundary = DateTimeOffset.UtcNow;
        var row = Event(1, "Error") with { Timestamp = boundary, OperationId = selected };
        var records = new[] { row, row with { Sequence = 2, Timestamp = boundary.AddSeconds(-1) }, row with { Sequence = 3, Timestamp = boundary.AddSeconds(1) },
            row with { Sequence = 4, OperationId = other }, row with { Sequence = 5, Component = "Images" }, row with { Sequence = 6, Message = "other" } };
        var filters = new ManagementFilters { Source = ManagementSource.Components, ComponentIds = [ManagementFilters.ComponentId("UI")], Importance = ManagementImportance.Errors,
            OperationId = selected, Since = boundary, Until = boundary, Search = "Witness", Presentation = ManagementPreset.All };
        var live = new ManagementView(); live.Add(records); live.Apply(filters); var saved = new ManagementView(); saved.Add(records.Select(x => x with { Readback = true })); saved.Apply(filters);
        Assert.Equal(1, Assert.Single(live.Rows()).Sequence); Assert.Equal(live.Rows().Select(x => x.Sequence), saved.Rows().Select(x => x.Sequence));
    }

    [Theory]
    [InlineData("")] [InlineData("0")] [InlineData("500.1")] [InlineData("1e3")]
    public void ValidDurationInputIsFiniteAndBlankDisables(string input) { Assert.True(ManagementFilters.TryDuration(input, out var value)); Assert.True(value is null || double.IsFinite(value.Value)); }
    [Theory]
    [InlineData("-1")] [InlineData("NaN")] [InlineData("Infinity")] [InlineData("1e999")] [InlineData("abc")]
    public void InvalidDurationDoesNotProduceAppliedThreshold(string input) { Assert.False(ManagementFilters.TryDuration(input, out var value)); Assert.Null(value); }
    [Fact]
    public void FractionalMillisecondsRespectCurrentCulture()
    {
        var before = CultureInfo.CurrentCulture; try { CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ru-RU"); Assert.True(ManagementFilters.TryDuration("500,1", out var value)); Assert.Equal(500.1, value); }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void ConnectionIdentityNormalizesAliasesDefaultsAndOrderButPreservesDsAuthAndOptions()
    {
        string a = "Server=Synthetic;Database=D;User ID=U;Password=synthetic-identity";
        var first = SqlConnectionIdentity.Capture("DS_doc", a);
        Assert.Equal(first.Id, SqlConnectionIdentity.Capture("DS_doc", "Pwd=synthetic-identity;UID=U;Initial Catalog=D;Data Source=Synthetic;Pooling=true;Persist Security Info=false").Id);
        foreach (string changed in new[] { a + ";Pooling=false", a + ";Encrypt=Optional", a.Replace("U;Password", "Second;Password"), a.Replace("synthetic-identity", "second-identity"), "Server=Synthetic;Database=D;Integrated Security=true" })
            Assert.NotEqual(first.Id, SqlConnectionIdentity.Capture("DS_doc", changed).Id);
        Assert.NotEqual(first.Id, SqlConnectionIdentity.Capture("DS_person", a).Id); Assert.Equal(a, first.Raw);
        Assert.Equal("NotProvided", SqlConnectionIdentity.Capture("DS_doc", null).Status);
        Assert.Equal("Unknown", SqlConnectionIdentity.Capture("DS_doc", "invalid").Status);
        using var provider = new Microsoft.Data.SqlClient.SqlConnection(a);
        Assert.False(new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(provider.ConnectionString).PersistSecurityInfo);
    }

    [Fact]
    public void SettingsMigrateAndNamedSetsPersistOnlyOpaqueSelectorsWhileAllSearchesStaySessionOnly()
    {
        var state = new ManagementFilters { SqlText = "synthetic-settings-sql", ConnectionSearch = "synthetic-settings-connection", Search = "synthetic-settings-global",
            ConnectionIds = ["DS_doc/" + ConnectionA.ToString("N")], DurationGreaterThan = 500.1 }.Validate();
        var settings = new ManagementFilterSettings { Last = state }.SaveNamed("Мой набор", state).Sanitize(); string json = JsonSerializer.Serialize(settings);
        foreach (string marker in new[] { "synthetic-settings-sql", "synthetic-settings-connection", "synthetic-settings-global" }) Assert.DoesNotContain(marker, json);
        var restored = ManagementFilterSettings.Read(json, out bool migrated); Assert.False(migrated); Assert.Equal(500.1, restored.Named[0].Conditions.DurationGreaterThan); Assert.Equal("", restored.Last.SqlText);
        var old = ManagementFilterSettings.Read("{\"Preset\":4,\"ErrorsOnly\":true,\"MinimumLevel\":\"Verbose\",\"DatabaseKey\":\"DS_doc\",\"MinimumDuration\":0}", out migrated);
        Assert.True(migrated); Assert.Equal(ManagementImportance.Errors, old.Last.Importance); Assert.Equal(ManagementSource.Sql, old.Last.Source); Assert.Equal(ManagementPreset.All, old.Last.Presentation);
        Assert.Throws<ArgumentException>(() => ManagementFilterSettings.Safe(new() { ConnectionIds = ["Password=synthetic-settings-connection"] }));
        Assert.Throws<ArgumentException>(() => ManagementFilterSettings.Read("{\"Version\":999}", out _));
        Assert.Throws<ArgumentException>(() => ManagementFilterSettings.Read("{\"Version\":2,\"Last\":null}", out _));
        Assert.Throws<ArgumentException>(() => ManagementFilterSettings.Read("{\"Version\":2,\"Named\":[null]}", out _));
    }

    [Fact]
    public async Task LargeSqlKeepsTypedMetadataAndFilesAndExportContainAllEventsButNoRawMarkers()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, QueueCapacity = 4096, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var diagnostics = new ManagementDiagnostics(provider, factory.CreateLogger("FilterFixture"));
        var connection = SqlConnectionIdentity.Capture("DS_doc", "Server=Synthetic;Database=D;User ID=U;Password=synthetic-protected-connection");
        long tick = Stopwatch.GetTimestamp(); Guid command = Guid.NewGuid();
        foreach (var outcome in Enum.GetValues<OperationOutcome>()) diagnostics.PublishSql(new(command = Guid.NewGuid(), null, "DS_doc", "Read", "Text", null, false,
            new Dictionary<string, string>(), outcome, ClientDuration: outcome == OperationOutcome.Active ? null : TimeSpan.FromMilliseconds(500.1),
            RawCommandText: "SELECT 'synthetic-protected-sql';" + new string('Ж', 16000), ParameterValues: new Dictionary<string, string> { ["@p"] = "synthetic-protected-parameter" },
            Connection: connection, StartTick: tick, Frequency: Stopwatch.Frequency));
        var events = provider.RawDiagnostics.Read(0).Events; Assert.Equal(5, events.Length);
        Assert.All(events, x => { Assert.Equal(connection.Id.ToString(), ManagementView.Field(x, "ConnectionIdentity")); Assert.Equal(tick.ToString(), ManagementView.Field(x, "StartTick")); Assert.Equal("True", ManagementView.Field(x, "TechnicalTruncation")); });
        Assert.All(events.Where(x => ManagementView.Field(x, "Outcome") is "Error" or "Timeout"), x => Assert.Equal("Error", x.Level));
        var view = new ManagementView(); view.Add(events); foreach (var quick in Enum.GetValues<ManagementQuickFilter>()) { view.ApplyQuick(quick); view.TogglePause(); _ = view.Rows(); view.TogglePause(); }
        view.Apply(new() { State = ManagementExecutionState.Active, Presentation = ManagementPreset.All });
        var active = Assert.Single(view.Rows());
        Assert.True(double.Parse(ManagementView.Field(active, "ElapsedMs"), System.Globalization.CultureInfo.InvariantCulture) >= 0);
        Assert.Equal(ManagementView.Field(active, "ElapsedMs"), ManagementView.Field(ManagementSafeExport.Protect(active), "ElapsedMs"));
        string exported = JsonSerializer.Serialize(events.Select(ManagementSafeExport.Protect)); await provider.DisposeAsync(); string file = string.Join("\n", directory.Lines);
        foreach (string marker in new[] { "synthetic-protected-connection", "synthetic-protected-sql", "synthetic-protected-parameter" }) { Assert.DoesNotContain(marker, file); Assert.DoesNotContain(marker, exported); }
        Assert.Equal(5, directory.Lines.Count(x => x.Contains("SqlCommandObservation"))); Assert.Equal(0, provider.DroppedCount);
        Assert.Contains(connection.Id.ToString()!, file);
    }

    [Fact]
    public void TargetedObserverOverheadIsMeasuredOnBoundedHistoryWithoutQueries()
    {
        var view = new ManagementView(); var records = Enumerable.Range(1, 4096).Select(i => Sql(i, i % 5 == 0 ? "Error" : "Success", i,
            i % 2 == 0 ? ConnectionA : ConnectionB, "SELECT [dbo].[Функция]();" + new string('Ж', 1024))).ToArray(); view.Add(records);
        view.Apply(new() { Importance = ManagementImportance.Errors, ConnectionIds = ["DS_doc/" + ConnectionA.ToString("N")], DurationGreaterThan = 500, SqlText = "Функция", Presentation = ManagementPreset.All });
        _ = view.Project(); long allocated = GC.GetAllocatedBytesForCurrentThread(); var timer = Stopwatch.StartNew();
        int visible = 0; for (int i = 0; i < 50; i++) visible = view.Project().Rows.Length; timer.Stop(); allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Assert.True(visible > 0); Assert.Equal(4096, view.Count);
        if (Environment.GetEnvironmentVariable("DOCVIEW_CONSOLE_FILTER_EVIDENCE") is { } path)
            File.WriteAllText(Path.Combine(path, "observer-overhead.json"), JsonSerializer.Serialize(new { Events = 4096, Iterations = 50, Milliseconds = timer.Elapsed.TotalMilliseconds,
                MeanMilliseconds = timer.Elapsed.TotalMilliseconds / 50, AllocatedBytes = allocated, Visible = visible, SqlQueries = 0, ObserverOnly = true }));
    }
}
