using System.Collections.Concurrent;
using System.Text;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Json;
using Serilog.Parsing;

namespace DocView.Tests;

/// <summary>Launch overrides and daily/console policies without production dependencies or UI ownership.</summary>
public sealed class StartupLoggingTests
{
    [Fact]
    public void DefaultsUseExecutableDirectoryAndThreeDaySizedPartsPolicy()
    {
        var options = DocViewLoggingOptions.Load("absent.json", _ => null);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "logs"), options.Directory); Assert.Equal(16 * 1024 * 1024, options.FileSizeLimitBytes);
        Assert.Equal(3, options.RetentionDays); Assert.Null(options.RetainedFileCount); Assert.False(options.DebugConsole);
    }
    [Fact]
    public void ExplicitLaunchOptionsOverrideEnvironmentAndKeepCategoryAndRemainingArguments()
    {
        using var directory = new LoggingTests.TemporaryLogs(); string file = Path.Combine(directory.Path, "appsettings.json");
        File.WriteAllText(file, """{"DocumentView":{"FullPageCacheEnabled":true},"Logging":{"LogLevel":{"Default":"Warning","Microsoft":"Error"}}}""");
        var cli = StartupCommandLine.Parse(["--demo","--FULL-PAGE-CACHE=false","--log-directory",directory.Path,
            "--log-level=Debug","--debug-console","--demo-display-profile","--log-level"]);
        var logging = cli.Apply(DocViewLoggingOptions.Load(file, name => name switch { "DOCVIEW_LOG_LEVEL" => "Critical", "DOCVIEW_LOG_DIRECTORY" => AppContext.BaseDirectory, _ => null }));
        var viewing = cli.Apply(DocumentViewRuntimeOptions.Load(file, _ => "true"));
        Assert.False(viewing.FullPageCacheEnabled); Assert.Equal(directory.Path, logging.Directory); Assert.Equal(LogLevel.Debug, logging.Levels["Default"]);
        Assert.Equal(LogLevel.Error, logging.Levels["Microsoft"]); Assert.True(logging.DebugConsole);
        Assert.Equal(new[] { "--demo", "--demo-display-profile", "--log-level" }, cli.RemainingArguments);
    }
    [Theory]
    [InlineData("--full-page-cache", "1")]
    [InlineData("--full-page-cache=secret-value", null)]
    [InlineData("--log-level", "9")]
    [InlineData("--log-directory", "relative-secret")]
    [InlineData("--log-directory", "\\\\server\\secret")]
    [InlineData("--debug-console=true", null)]
    [InlineData("--log-level", null)]
    [InlineData("--log-level=", null)]
    public void InvalidOptionsFailWithOnlyFixedSafeCode(string option, string? value)
    {
        var error = Assert.Throws<StartupOptionException>(() => StartupCommandLine.Parse(value is null ? [option] : [option, value]));
        Assert.DoesNotContain("secret", error.Message, StringComparison.OrdinalIgnoreCase); Assert.DoesNotContain(option, error.Message, StringComparison.Ordinal);
        Assert.True(error.IssueCode.EndsWith("Invalid", StringComparison.Ordinal) || error.IssueCode == "LaunchOptionValueMissing");
    }
    [Fact]
    public void MissingValueAndCaseInsensitiveDuplicatesAreRejected()
    {
        Assert.Equal("LaunchOptionValueMissing", Assert.Throws<StartupOptionException>(() => StartupCommandLine.Parse(["--log-level", "--demo"])).IssueCode);
        Assert.Equal("LaunchOptionDuplicate", Assert.Throws<StartupOptionException>(() => StartupCommandLine.Parse(["--full-page-cache=true", "--FULL-PAGE-CACHE", "false"])).IssueCode);
        Assert.Equal("LaunchOptionDuplicate", Assert.Throws<StartupOptionException>(() => StartupCommandLine.Parse(["--debug-console", "--debug-console"])).IssueCode);
    }
    [Fact]
    public async Task DefaultSizeRotationKeepsBothPartsInTheSameDayAcrossRuns()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var options = new DocViewLoggingOptions { Directory = directory.Path };
        string folder = DailyDirectoryFileSink.PrepareDay(options, DateOnly.FromDateTime(DateTime.Now)); string path = Path.Combine(folder, "docview.jsonl");
        byte[] line = Encoding.UTF8.GetBytes("{\"Fixture\":\"" + new string('x', 48 * 1024) + "\"}\n");
        await using (var file = File.Create(path)) for (int index = 0; index < 360; index++) await file.WriteAsync(line);
        for (int run = 0; run < 2; run++)
        {
            await using var provider = new JsonFileLoggerProvider(directory.Path); provider.CreateLogger("Launch").LogInformation("Daily continuation {Run}", run);
            await provider.DisposeAsync(); Assert.Null(provider.LastWriteError);
        }
        Assert.Single(Directory.GetFiles(folder, "*.jsonl")); Assert.Equal(3, Directory.GetFiles(directory.Path, "*.jsonl", SearchOption.AllDirectories).Length); Assert.True(new FileInfo(path).Length > 16 * 1024 * 1024);
        Assert.Single(Directory.GetDirectories(directory.Path));
        Assert.Equal(2, directory.Lines.Count(x => x.Contains("Daily continuation", StringComparison.Ordinal)));
    }
    [Fact]
    public async Task ConcurrentInstancesReserveSeparateOwnedRunFiles()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var providers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => new JsonFileLoggerProvider(directory.Path))));
        try
        {
            for (int index = 0; index < providers.Length; index++) providers[index].CreateLogger("Concurrent").LogInformation("Concurrent instance {Index}", index);
            await Task.WhenAll(providers.Select(x => x.DisposeAsync().AsTask()));
            Assert.All(providers, x => Assert.Equal(0, x.WriteFailureCount));
            Assert.Equal(8, directory.Lines.Count(x => x.Contains("Concurrent instance", StringComparison.Ordinal)));
            Assert.Equal(8, Directory.GetFiles(directory.Path, "*.jsonl", SearchOption.AllDirectories).Length);
        }
        finally { foreach (var provider in providers) await provider.DisposeAsync(); }
    }
    [Fact]
    public async Task ThreeDayRetentionRemovesOnlyRecognizedOldLogFiles()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var options = new DocViewLoggingOptions { Directory = directory.Path };
        for (int day = 1; day <= 20; day++)
        {
            string folder = DailyDirectoryFileSink.PrepareDay(options, DateOnly.FromDateTime(DateTime.Now.AddDays(-day)));
            File.WriteAllText(Path.Combine(folder, "docview.jsonl"), "{}\n"); File.WriteAllText(Path.Combine(folder, "docview_001.jsonl"), "{}\n");
        }
        string unrelated = Path.Combine(directory.Path, "operator.jsonl"); File.WriteAllText(unrelated, "keep");
        await using var provider = new JsonFileLoggerProvider(directory.Path); provider.CreateLogger("Launch").LogInformation("Fourteen-day retention"); await provider.DisposeAsync();
        Assert.Equal(3, Directory.GetDirectories(directory.Path).Length); Assert.True(File.Exists(unrelated));
        Assert.False(Directory.Exists(Path.Combine(directory.Path, DateTime.Now.AddDays(-15).ToString("yyyy-MM-dd"))));
        Assert.Equal(5, Directory.GetFiles(directory.Path, "*.jsonl", SearchOption.AllDirectories).Count(x => Path.GetFileName(x).StartsWith("docview", StringComparison.Ordinal)));
    }
    [Fact]
    public void DayTransitionRoutesQueuedEventsByTimestampAndNeverDeletesUnownedOrUnknownFiles()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var options = new DocViewLoggingOptions { Directory = directory.Path };
        var day = DateOnly.FromDateTime(DateTime.Now); string old = DailyDirectoryFileSink.PrepareDay(options, day.AddDays(-30));
        File.WriteAllText(Path.Combine(old, "docview_123.jsonl"), "{}\n"); File.WriteAllText(Path.Combine(old, "user-note.txt"), "keep");
        string unowned = Path.Combine(directory.Path, day.AddDays(-31).ToString("yyyy-MM-dd")); Directory.CreateDirectory(unowned);
        File.WriteAllText(Path.Combine(unowned, "docview.jsonl"), "keep");
        using var sink = new DailyDirectoryFileSink(options, new JsonFormatter(), _ => Assert.Fail("Unexpected cleanup failure"));
        var template = new MessageTemplateParser().Parse("Day routing");
        sink.Emit(new(new DateTimeOffset(day.ToDateTime(new(12, 0))), LogEventLevel.Information, null, template, []));
        sink.Emit(new(new DateTimeOffset(day.AddDays(1).ToDateTime(new(12, 0))), LogEventLevel.Information, null, template, []));
        sink.Emit(new(new DateTimeOffset(day.ToDateTime(new(23, 59))), LogEventLevel.Information, null, template, []));
        sink.Dispose();
        Assert.Equal(2, File.ReadLines(DailyDirectoryFileSink.FirstPath(options, day)).Count());
        Assert.Single(File.ReadLines(DailyDirectoryFileSink.FirstPath(options, day.AddDays(1))));
        Assert.False(File.Exists(Path.Combine(old, "docview_123.jsonl"))); Assert.True(File.Exists(Path.Combine(old, "user-note.txt")));
        Assert.True(File.Exists(Path.Combine(unowned, "docview.jsonl"))); Assert.True(File.Exists(Path.Combine(old, DailyDirectoryFileSink.RunMarkerName)));
    }
    [Fact]
    public async Task ConsoleReceivesSanitizedDebugEvenWhenFileRequiresWarning()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var console = new CaptureSink();
        await using var provider = new JsonFileLoggerProvider(new()
        {
            Directory = directory.Path,
            DebugConsole = true,
            DisableAnonymization = false,
            Levels = new Dictionary<string, LogLevel> { { "Default", LogLevel.Warning } }
        }, null, testConsoleSink: console);
        var log = provider.CreateLogger("Launch"); Assert.True(log.IsEnabled(LogLevel.Debug)); Assert.True(log.IsEnabled(LogLevel.Trace));
        log.LogDebug("Console detail {Token}", "secret-token"); log.LogWarning("File and console warning"); await provider.DisposeAsync();
        Assert.Contains(console.Events, x => x.Level == LogEventLevel.Debug); Assert.DoesNotContain("secret-token", string.Join("\n", console.Events.Select(x => x.RenderMessage())));
        Assert.Contains("REDACTED", string.Join("\n", console.Events.Select(x => x.RenderMessage())));
        Assert.Contains(directory.Lines, x => x.Contains("Console detail", StringComparison.Ordinal));
        Assert.Contains(directory.Lines, x => x.Contains("File and console warning", StringComparison.Ordinal)); Assert.False(provider.ConsoleAvailable);
    }
    [Fact]
    public async Task BlockedConsoleDoesNotDelayFileOrProducerAndDrainHasDeadline()
    {
        using var directory = new LoggingTests.TemporaryLogs(); using var console = new BlockedConsole();
        await using var provider = new JsonFileLoggerProvider(new() { Directory = directory.Path, DebugConsole = true, QueueCapacity = 256, ConsoleQueueCapacity = 2, ShutdownTimeoutSeconds = 1 }, null, testConsoleSink: console);
        var log = provider.CreateLogger("Launch");
        try
        {
            log.LogDebug("Hold terminal"); await console.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
            await Task.Run(() => { for (int i = 0; i < 100; i++) log.LogDebug("Console burst {Index}", i); log.LogInformation("Independent file write"); }).WaitAsync(TimeSpan.FromSeconds(1));
            // A timed-out shutdown is not proof that its file consumer has finished scheduling under suite load.
            // Observe the independent file while the console is still blocked, then test the drain deadline.
            using var fileDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!ReadActiveLogLines(directory.Path).Any(x => x.Contains("Independent file write", StringComparison.Ordinal)))
                await Task.Delay(20, fileDeadline.Token);
            await provider.DisposeAsync(); Assert.True(provider.ShutdownTimedOut); Assert.True(provider.ConsoleDroppedCount > 0);
            Assert.Contains(ReadActiveLogLines(directory.Path), x => x.Contains("Independent file write", StringComparison.Ordinal));
        }
        finally { console.Release.Set(); await provider.DisposeAsync(); }
    }

    // The file consumer remains open while this test proves that a blocked console cannot delay it.
    private static string[] ReadActiveLogLines(string directory)
    {
        List<string> lines = [];
        foreach (string file in Directory.GetFiles(directory, "*.jsonl", SearchOption.AllDirectories))
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line) lines.Add(line);
        }
        return [.. lines];
    }
    [Fact]
    public async Task ConsoleFailureDoesNotDisableFileAndIsCountedSeparately()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new() { Directory = directory.Path, DebugConsole = true }, null, testConsoleSink: new FailedConsole());
        provider.CreateLogger("Launch").LogWarning("Disk survives console failure"); await provider.DisposeAsync();
        Assert.True(provider.ConsoleWriteFailureCount > 0); Assert.Equal(0, provider.WriteFailureCount);
        Assert.Contains(directory.Lines, x => x.Contains("Disk survives", StringComparison.Ordinal));
    }
    [Fact]
    public async Task ProductionInformationAndDebugConsoleExcludeCredentialsPersonalDataAndExceptionMessages()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var console = new CaptureSink();
        await using var provider = new JsonFileLoggerProvider(new() { Directory = directory.Path, DebugConsole = true, DisableAnonymization = false }, null, testConsoleSink: console);
        var log = provider.CreateLogger("Production");
        using (log.BeginScope(new Dictionary<string, object>{{"UserName","sensitive-user"},{"PersonName","sensitive-person"},
            {"ApiKey","sensitive-key"},{"Capability","sensitive-capability"},{"Phone","sensitive-phone"},{"Address","sensitive-address"}}))
        {
            log.LogInformation("Operation {DocumentId} {EmployeeName} {ConnectionString}", 123, "sensitive-employee", "sensitive-connection");
            log.LogDebug("Diagnostic {DocumentTitle} {MessageText}", "sensitive-title", "sensitive-message");
            log.LogError(new IOException("sensitive-error"), "Operation failed");
        }
        await provider.DisposeAsync(); string disk = string.Join("\n", directory.Lines); string terminal = string.Join("\n", console.Events.Select(x => x.RenderMessage() + string.Join(" ", x.Properties.Values)));
        Assert.DoesNotContain("sensitive-", disk, StringComparison.Ordinal); Assert.DoesNotContain("sensitive-", terminal, StringComparison.Ordinal);
        Assert.Contains("123", disk, StringComparison.Ordinal); Assert.Contains("REDACTED", disk, StringComparison.Ordinal); Assert.Contains("REDACTED", terminal, StringComparison.Ordinal);
    }
    private sealed class CaptureSink : ILogEventSink
    {
        internal readonly ConcurrentQueue<LogEvent> Events = new();
        public void Emit(LogEvent value) => Events.Enqueue(value);
    }
    private sealed class FailedConsole : ILogEventSink { public void Emit(LogEvent value) => throw new IOException("secret console path"); }
    private sealed class BlockedConsole : ILogEventSink, IDisposable
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly ManualResetEventSlim Release = new();
        public void Emit(LogEvent value) { Entered.TrySetResult(); Release.Wait(); }
        public void Dispose() => Release.Dispose();
    }
}
