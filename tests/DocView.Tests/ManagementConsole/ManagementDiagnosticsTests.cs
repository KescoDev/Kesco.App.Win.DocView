using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text.Json;
using System.IO.Pipes;

namespace DocView.Tests;

public sealed class ManagementDiagnosticsTests
{
    [Fact]
    public async Task SessionVariableEditsTargetAuthenticatedResidentAndRefuseStaleValues()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(directory.Path);
        var environment = new FixtureEnvironment();
        string fixture = Guid.NewGuid().ToString("N");
        await using var host = new ManagementDiagnosticHost(provider, provider.CreateLogger("Management"), fixture, environment);
        await host.StartAsync(); var client = new ManagementDiagnosticClient(fixture);
        Assert.Null((await client.ReadEnvironmentAsync("DOCVIEW_SYNTHETIC")).Environment!.Value);
        var saved = await client.EditEnvironmentAsync(new("DOCVIEW_SYNTHETIC", null, "password=synthetic-env-marker"));
        Assert.Equal("SavedResidentProcessOnly", saved.Environment!.Code);
        Assert.Equal("password=synthetic-env-marker", environment.Value);
        Assert.Equal("ConflictReloadRequired", (await client.EditEnvironmentAsync(new("DOCVIEW_SYNTHETIC", null, "wrong"))).Environment!.Code);
        Assert.Equal("EnvironmentInputInvalid", (await client.EditEnvironmentAsync(new("bad=key", null, "wrong"))).Environment!.Code);
        Assert.Equal("SavedResidentProcessOnly", (await client.EditEnvironmentAsync(new("DOCVIEW_SYNTHETIC", environment.Value, null))).Environment!.Code);
        Assert.Null(environment.Value);
        Assert.DoesNotContain("synthetic-env-marker", JsonSerializer.Serialize(provider.RawDiagnostics.Read(0).Events));
    }
    private sealed class FixtureEnvironment : IManagementSessionEnvironment
    {
        internal string? Value;
        public string? Read(string key) => key == "DOCVIEW_SYNTHETIC" ? Value : null;
        public void Write(string key, string? value) { Assert.Equal("DOCVIEW_SYNTHETIC", key); Value = value; }
    }

    [Fact]
    public void PublicConsolePreservesNormalGuiStartupAndObserverCannotRecurse()
    {
        var launch = ManagementConsoleLaunch.Parse(["--console", "--demo", "--log-level", "Trace"]);
        Assert.True(launch.OpenConsole);
        Assert.False(launch.ObserverOnly);
        Assert.Equal(new[] { "--demo", "--log-level", "Trace" }, launch.ApplicationArguments);
        var start = ManagementConsoleLaunch.CreateObserverStartInfo(@"C:\Program Files\DocView\DocView.exe");
        Assert.False(start.UseShellExecute);
        Assert.Equal(ManagementConsoleLaunch.ObserverArgument, Assert.Single(start.ArgumentList));
        var observer = ManagementConsoleLaunch.Parse(start.ArgumentList.ToArray());
        Assert.True(observer.ObserverOnly);
        Assert.False(observer.OpenConsole);
        Assert.Empty(observer.ApplicationArguments);
        Assert.False(ManagementConsoleLaunch.Parse(["--demo"]).OpenConsole);
        Assert.Throws<StartupOptionException>(() => ManagementConsoleLaunch.Parse(["--console", "--console"]));
        Assert.Throws<StartupOptionException>(() => ManagementConsoleLaunch.Parse(["--console=true"]));
        Assert.Throws<StartupOptionException>(() => ManagementConsoleLaunch.Parse([ManagementConsoleLaunch.ObserverArgument, "--demo"]));
    }

    [Fact]
    public async Task ResidentWpfExceptionReachesObserverThroughCommonLogger()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(directory.Path);
        using var factory = DocViewLoggingComposition.CreateFactory(provider);
        string fixture = Guid.NewGuid().ToString("N");
        await using var host = new ManagementDiagnosticHost(provider, factory.CreateLogger("Management"), fixture);
        await host.StartAsync();
        factory.CreateLogger("DocView.Presentation.Wpf.DesktopExceptionObserver").LogCritical(
            new EventId(1003, "UnhandledUiFailure"), new InvalidOperationException("password=wpf-synthetic-marker"),
            "Unhandled desktop operation failed; application shutdown requested");
        var response = await new ManagementDiagnosticClient(fixture).ReadAsync(0);
        var failure = Assert.Single(response.Events, x => x.EventId == 1003);
        Assert.Contains("wpf-synthetic-marker", JsonSerializer.Serialize(failure));
        Assert.DoesNotContain("wpf-synthetic-marker", JsonSerializer.Serialize(ManagementSafeExport.Protect(failure)));
        Assert.Equal(Environment.ProcessId, response.Snapshot.ProcessId);
    }

    [Fact]
    public async Task EveryLevelAndSqlAttemptReachesFileIndependentlyOfDisplay()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path,
            Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.None }, QueueCapacity = 4096 });
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var log = factory.CreateLogger("SQL");
        foreach (var level in Enum.GetValues<LogLevel>().Where(x => x != LogLevel.None))
        { Assert.True(log.IsEnabled(level)); log.Log(level, new EventId(333), "Level witness {Level}", level); }
        var diagnostics = new ManagementDiagnostics(provider, log);
        var command = new SqlCommandObservation(Guid.NewGuid(), Guid.NewGuid(), "DS_doc", "ReadSynthetic", "Text",
            """
                SELECT document_id
                FROM Synthetic
                WHERE document_id = @id
                """, true, new Dictionary<string, string> { ["@id"] = "Int32" }, OperationOutcome.Active);
        diagnostics.PublishSql(command); diagnostics.PublishSql(command with { Outcome = OperationOutcome.Success, ClientDuration = TimeSpan.FromMilliseconds(12), AffectedRows = 1 });
        diagnostics.PublishSql(command with { CommandId = Guid.NewGuid(), Outcome = OperationOutcome.Error, SafeError = "password=secret-marker" });
        diagnostics.PublishSql(command with { CommandId = Guid.NewGuid(), SourceControlledText = false, SafeCommandText = "SELECT 'secret-marker'" });
        using var failures = SqlDiagnosticLogging.CreateSession(log, new());
        var failure = new SqlDiagnostic("DS_doc", SqlDiagnosticKind.Execution, "ReadSynthetic", "Text", 208, 1, 16, "SqlException", -1, "Synthetic error");
        Assert.True(failures.Publish(failure)); Assert.False(failures.Publish(failure));
        var events = provider.Diagnostics.Read(0).Events;
        var view = new ManagementView(); view.Add(events);
        foreach (var preset in Enum.GetValues<ManagementPreset>()) { view.Preset = preset; view.TogglePause(); _ = view.Rows(); view.TogglePause(); }
        view.Preset = ManagementPreset.SqlOnly;
        Assert.Equal(3, view.Rows().Count(ManagementView.IsSqlCommand)); Assert.All(view.Rows(), x => Assert.True(ManagementView.IsSql(x)));
        Assert.Contains(view.Rows(), ManagementView.IsSqlDiagnostic);
        await provider.DisposeAsync();
        string text = string.Join("\n", directory.Lines);
        Assert.Equal(6, directory.Lines.Count(x => x.Contains("Level witness", StringComparison.Ordinal)));
        Assert.Equal(4, directory.Lines.Count(x => x.Contains("SqlCommandObservation", StringComparison.Ordinal)));
        Assert.Equal(2, directory.Lines.Count(x => x.Contains("SqlDiagnostic", StringComparison.Ordinal)));
        Assert.Contains(directory.Lines, line =>
        {
            using var json = JsonDocument.Parse(line);
            return json.RootElement.TryGetProperty("Properties", out var properties)
                && properties.TryGetProperty("SafeCommand", out var sql) && sql.GetString() == command.SafeCommandText;
        });
        Assert.Contains("secret-marker", text);
        Assert.Equal(0, provider.DroppedCount);
    }

    [Fact]
    public async Task AuthenticatedPipeDisconnectDoesNotCloseHostAndObserversAreIndependent()
    {
        Assert.True(OperatingSystem.IsWindows());
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(directory.Path);
        string fixture = Guid.NewGuid().ToString("N");
        await using var host = new ManagementDiagnosticHost(provider, provider.CreateLogger("Management"), fixture);
        await host.StartAsync(); host.UiHeartbeat(); host.SetWorkload(2, 3);
        var first = await new ManagementDiagnosticClient(fixture).ReadAsync(0);
        Assert.Equal(Environment.ProcessId, first.Snapshot.ProcessId); Assert.Equal(2, first.Snapshot.Workers);
        var operation = Guid.NewGuid(); host.PublishOperation(new(operation, null, "Save", "Admitted", OperationOutcome.Active, TimeSpan.Zero));
        var second = await new ManagementDiagnosticClient(fixture).ReadAsync(0);
        Assert.Single(second.Snapshot.ActiveOperations); Assert.NotNull(second.Snapshot.UiHeartbeatAge);
        host.PublishOperation(new(operation, null, "Save", "Completed", OperationOutcome.Success, TimeSpan.FromMilliseconds(20)));
        Assert.Empty(host.Snapshot().ActiveOperations);
        Assert.NotEmpty(second.Events);
    }

    [Fact]
    public void ConnectionDraftPreservesKeywordsAndRefusesExternalChangeWithoutWritingOtherKeys()
    {
        var writer = new Writer(); var editor = new ManagementConnectionEditor(writer);
        var draft = editor.Open("DS_doc"); Assert.Equal("Environment", draft.Summary.Source);
        Assert.False(draft.Changed); Assert.Equal("Unchanged", draft.Save().Code); Assert.Empty(writer.Values);
        Assert.True(draft.SetField("Initial Catalog", "Second").Success);
        Assert.Contains("secret-marker", string.Join("", draft.DisplayFields.Values));
        writer.Values["DS_doc"] = "Server=Changed;Database=Changed;Integrated Security=true";
        Assert.Equal("ConflictReloadRequired", draft.Save().Code); Assert.Single(writer.Values);
        var current = editor.Open("DS_doc"); current.SetField("Initial Catalog", "Third");
        Assert.Equal("SavedRestartRequired", current.Save().Code); Assert.Single(writer.Values);
        Assert.Throws<ArgumentException>(() => editor.Open("DS_invalid"));
    }

    [Fact]
    public void SqlRowsRetainParallelCommandsAndPauseDoesNotStopCollection()
    {
        var view = new ManagementView { Preset = ManagementPreset.SqlOnly };
        var first = Guid.NewGuid(); var second = Guid.NewGuid();
        ManagementEvent Event(int sequence, Guid id, string outcome) => new(sequence, DateTimeOffset.UtcNow, "Information", 3101,
            "SQL", "Read", null, "Safe SQL", new Dictionary<string, string> { ["CommandId"] = id.ToString(), ["Outcome"] = outcome });
        view.Add([Event(1, first, "Active"), Event(2, second, "Active")]); view.TogglePause();
        view.Add([Event(3, first, "Success")]); Assert.Equal(3, view.Count); Assert.All(view.Rows(), x => Assert.Equal("Active", ManagementView.Field(x, "Outcome")));
        view.TogglePause(); Assert.Equal(2, view.Rows().Length); Assert.Contains(view.Rows(), x => ManagementView.Field(x, "Outcome") == "Success");
    }
    private sealed class Writer : IManagementConnectionWriter
    {
        internal Dictionary<string, object?> Values = new();
        public (bool Exists, object? Value) ReadRegistry(string key) => (Values.ContainsKey(key), Values.GetValueOrDefault(key));
        public string? ReadEnvironment(string key) => key == "DS_doc" ? "Server=Synthetic;Database=First;User ID=user;Password=secret-marker;Application Name=Fixture;Packet Size=4096" : null;
        public bool TryWrite(string key, bool expectedExists, object? expectedValue, string value)
        { var current = ReadRegistry(key); if (current.Exists != expectedExists || !Equals(current.Value, expectedValue)) return false; Values[key] = value; return true; }
    }

    [Fact]
    public void ExportProtectsHistoricalSecretsAndControlCharacters()
    {
        var item = new ManagementEvent(1, DateTimeOffset.UtcNow, "Error", 12, "SQL", "Read", null,
            "Failure password=historical-marker; \u001b[31m", new Dictionary<string, string>
            { ["Password"] = "historical-marker", ["ConnectionString"] = "Server=S;Database=D;Password=historical-marker", ["Content"] = "document-marker" });
        string json = JsonSerializer.Serialize(ManagementSafeExport.Protect(item));
        Assert.DoesNotContain("historical-marker", json); Assert.DoesNotContain("document-marker", json); Assert.DoesNotContain("\\u001B", json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task OrdinaryConsoleRetainsRawSqlSecretsAndExceptionsWhileFileAndExportStayProtected()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var logger = factory.CreateLogger("RawConsole");
        logger.LogError(new InvalidOperationException("password=raw-error-marker"), "Raw settings {Password} {Cookie} {ConnectionString}",
            "raw-password-marker", "raw-cookie-marker", "Server=Synthetic;Database=D;User ID=U;Password=raw-connection-marker");
        var diagnostics = new ManagementDiagnostics(provider, logger);
        diagnostics.PublishSql(new(Guid.NewGuid(), null, "DS_doc", "Read", "Text", null, false,
            new Dictionary<string, string> { ["@value"] = "String" }, OperationOutcome.Success,
            RawCommandText: """
                SELECT 'raw-literal-marker'
                WHERE @value IS NOT NULL
                """, ParameterValues: new Dictionary<string, string>
            { ["@value"] = "raw-parameter-marker", ["@null"] = "DBNull" }, RawError: "raw-provider-marker"));
        string raw = JsonSerializer.Serialize(provider.RawDiagnostics.Read(0).Events);
        foreach (string marker in new[] { "raw-error-marker", "raw-password-marker", "raw-cookie-marker", "raw-connection-marker", "raw-literal-marker", "raw-parameter-marker", "raw-provider-marker" }) Assert.Contains(marker, raw);
        string export = JsonSerializer.Serialize(provider.RawDiagnostics.Read(0).Events.Select(ManagementSafeExport.Protect));
        await provider.DisposeAsync(); string file = string.Join("\n", directory.Lines);
        foreach (string marker in new[] { "raw-error-marker", "raw-password-marker", "raw-cookie-marker", "raw-connection-marker", "raw-literal-marker", "raw-parameter-marker", "raw-provider-marker" })
        { Assert.DoesNotContain(marker, file); Assert.DoesNotContain(marker, export); }
        const string control = "\u001b[31m\n\\u001B";
        Assert.Equal("\\u001B[31m\\u000A\\\\u001B", ConsoleText.Escape(control));
    }

    [Fact]
    public async Task MalformedObserverCannotStopResidentOrCommonLogger()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(directory.Path);
        string fixture = Guid.NewGuid().ToString("N");
        await using var host = new ManagementDiagnosticHost(provider, provider.CreateLogger("Management"), fixture); await host.StartAsync();
        await using (var malformed = new NamedPipeClientStream(".", ManagementPipeIdentity.Name(fixture), PipeDirection.InOut, PipeOptions.Asynchronous,
            System.Security.Principal.TokenImpersonationLevel.Impersonation))
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await malformed.ConnectAsync(deadline.Token);
            await malformed.WriteAsync(BitConverter.GetBytes(int.MaxValue), deadline.Token);
        }
        var result = await new ManagementDiagnosticClient(fixture).ReadAsync(0); Assert.Equal(Environment.ProcessId, result.Snapshot.ProcessId);
        provider.CreateLogger("Witness").LogTrace("Resident remains live after malformed observer"); await provider.DisposeAsync();
        Assert.Contains(directory.Lines, x => x.Contains("Resident remains live", StringComparison.Ordinal));
    }

    [Fact]
    public async Task EightSlowObserversCannotExhaustListenerPermanently()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(directory.Path);
        string fixture = Guid.NewGuid().ToString("N");
        await using var host = new ManagementDiagnosticHost(provider, provider.CreateLogger("Management"), fixture); await host.StartAsync();
        var observers = new List<NamedPipeClientStream>();
        try
        {
            for (int index = 0; index < 8; index++)
            {
                var observer = new NamedPipeClientStream(".", ManagementPipeIdentity.Name(fixture), PipeDirection.InOut, PipeOptions.Asynchronous,
                    System.Security.Principal.TokenImpersonationLevel.Impersonation); observers.Add(observer);
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3)); await observer.ConnectAsync(deadline.Token);
            }
        }
        finally { foreach (var observer in observers) await observer.DisposeAsync(); }
        var result = await new ManagementDiagnosticClient(fixture).ReadAsync(0);
        Assert.Equal(Environment.ProcessId, result.Snapshot.ProcessId);
    }

    [Fact]
    public async Task BoundedPlannedBurstHasNoFileLossAndRecordsProducerOverhead()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = directory.Path, QueueCapacity = 4096 }); var log = provider.CreateLogger("Overhead");
        log.LogTrace("Warmup"); var elapsed = Stopwatch.StartNew();
        for (int index = 0; index < 256; index++) log.LogTrace(new EventId(3190), "Measured synthetic burst {Index}", index);
        elapsed.Stop(); await provider.DisposeAsync();
        Assert.Equal(256, directory.Lines.Count(x => x.Contains("Measured synthetic burst", StringComparison.Ordinal)));
        Assert.Equal(0, provider.DroppedCount);
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "DocView-management-overhead.json"), JsonSerializer.Serialize(new
        { Events = 256, ProducerMilliseconds = elapsed.Elapsed.TotalMilliseconds, ProviderDropped = provider.DroppedCount,
            ObserverCapacity = 4096, FileQueueCapacity = 4096, Kind = "affected bounded synthetic burst, not broad benchmark" }));
    }

    [Fact]
    public void SavedReadbackSkipsOversizedLineAndPreservesFollowingOriginalValues()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        File.WriteAllText(Path.Combine(directory.Path, "docview-test.jsonl"), new string('x', 100000) + "\n{\"value\":\"already-protected-value\"}\n");
        Assert.Equal("{\"value\":\"already-protected-value\"}", Assert.Single(BoundedDiagnosticReadback.Read(directory.Path)));
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel();
        Assert.Throws<OperationCanceledException>(() => BoundedDiagnosticReadback.Read(directory.Path, cancelled.Token));
    }

    [Fact]
    public void BriefAggregatesRepeatedErrorsAndRawPropertySearchDoesNotAlterHistory()
    {
        var view = new ManagementView { Preset = ManagementPreset.Brief };
        var first = new ManagementEvent(1, DateTimeOffset.UtcNow, "Error", 3200, "Fixture", "Read", null,
            "Repeated failure", new Dictionary<string, string> { ["RawValue"] = "synthetic-search-marker" });
        view.Add([first, first with { Sequence = 2 }]);
        Assert.Equal("2", ManagementView.Field(Assert.Single(view.Rows()), "RepeatCount"));
        view.Search = "synthetic-search-marker"; Assert.Single(view.Rows());
        view.Search = "absent"; Assert.Empty(view.Rows()); Assert.Equal(2, view.Count);
        view.ResetFilters(); view.Preset = ManagementPreset.All; Assert.Equal(2, view.Rows().Length);
    }

    [Fact]
    public void OperationWindowKeepsParallelMeasurementsDistinctAndExpiresMonotonically()
    {
        var clock = new StatisticsClock(); var statistics = new OperationStatistics(clock) { Interval = TimeSpan.FromMinutes(1) };
        var first = new OperationObservation(Guid.NewGuid(), null, "Read", "Complete", OperationOutcome.Success, TimeSpan.FromMilliseconds(300));
        statistics.Add(first); statistics.Add(first with { Outcome = OperationOutcome.Error });
        statistics.Add(first with { OperationId = Guid.NewGuid(), Elapsed = TimeSpan.FromMilliseconds(500) });
        statistics.Add(new(Guid.NewGuid(), null, "Parent", "Complete", OperationOutcome.Cancelled, TimeSpan.FromMilliseconds(900)));
        var reads = statistics.Read().Single(x => x.Operation == "Read");
        Assert.Equal(2, reads.Count); Assert.Equal(400, reads.MeanMs); Assert.Equal(500, reads.P95Ms);
        Assert.Equal(1, statistics.Outcomes().Single(x => x.Operation == "Parent").Cancelled);
        clock.Stamp += 61000; Assert.Empty(statistics.Read()); Assert.Empty(statistics.Outcomes());
    }
    private sealed class StatisticsClock : TimeProvider
    {
        internal long Stamp;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Stamp;
    }
}
