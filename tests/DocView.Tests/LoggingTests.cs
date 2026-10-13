using System.Text.Json;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace DocView.Tests;

/// <summary>Collector contracts: async correlation/privacy, real rolling/shared files, and deterministic overload/failure/drain.</summary>
public sealed class LoggingTests
{
    [Fact]
    public async Task IncomingReadLogsActualSharingCauseBeforeBusyTranslationAndNeverLogsSourceName()
    {
        using var directory = new TemporaryLogs(); string source = Path.Combine(directory.Path, "private-incoming-fax.tif");
        await File.WriteAllBytesAsync(source, [1, 2, 3]); var identity = Guid.NewGuid(); var operation = Guid.NewGuid();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        var logger = factory.CreateLogger<DirectoryIncomingFileSource>();
        await using var incoming = new DirectoryIncomingFileSource(directory.Path, DocView.Domain.IncomingFolderKind.SystemFolder,
            identity, TimeSpan.FromMilliseconds(1), logger);
        using (logger.BeginScope(new Dictionary<string, object?> { ["OperationId"] = operation }))
        using (var held = new FileStream(source, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            var file = (await incoming.FindAsync(Path.GetFileName(source), default))!;
            Assert.Equal(DocView.Domain.DeliveryIssue.Busy,
                (await Assert.ThrowsAsync<DocView.Application.DeliveryRefusalException>(async () => await incoming.OpenReadyAsync(file, default))).Issue);
            await Task.Delay(20);
            Assert.Equal(DocView.Domain.DeliveryIssue.Busy,
                (await Assert.ThrowsAsync<DocView.Application.DeliveryRefusalException>(async () => await incoming.OpenReadyAsync(file, default))).Issue);
        }
        await sink.DisposeAsync();
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("Incoming source", StringComparison.Ordinal)));
        var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(operation, fields.GetProperty("OperationId").GetGuid()); Assert.Equal(identity, fields.GetProperty("ItemId").GetGuid());
        Assert.Equal("OpenReady", fields.GetProperty("Step").GetString()); Assert.Equal("Busy", fields.GetProperty("Outcome").GetString());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.Equal("SharingViolation", fields.GetProperty("FileSharingIssue").GetString());
        Assert.DoesNotContain(source, record.RootElement.GetRawText()); Assert.DoesNotContain("private-incoming-fax", record.RootElement.GetRawText());
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(source));
    }

    [Fact]
    public async Task ActualWindowsSharingViolationKeepsNumericCauseAndPrivatePathOutOfLogs()
    {
        Assert.True(OperatingSystem.IsWindows());
        using var directory = new TemporaryLogs();
        string source = Path.Combine(directory.Path, "private-lock-source.bin"); await File.WriteAllTextAsync(source, "private-document-bytes");
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false }); var log = sink.CreateLogger("FileSharing");
        var operation = Guid.NewGuid();
        using (var held = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var failure = Assert.Throws<IOException>(() => { using var blocked = File.OpenRead(source); });
            Assert.Equal(32, failure.HResult & 0xffff);
            using (log.BeginScope(new Dictionary<string, object> { ["OperationId"] = operation }))
                log.LogError(new InvalidOperationException("private-wrapper-message", failure), "File action failed at {Step}", "OpenSource");
        }
        using (var reopened = File.OpenRead(source)) Assert.Equal(22, reopened.Length);
        Assert.Equal("private-document-bytes", await File.ReadAllTextAsync(source));
        await sink.DisposeAsync();
        string line = Assert.Single(directory.Lines, value => value.Contains("File action failed", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(operation, fields.GetProperty("OperationId").GetGuid());
        Assert.Equal("OpenSource", fields.GetProperty("Step").GetString());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.Equal("SharingViolation", fields.GetProperty("FileSharingIssue").GetString());
        Assert.Contains("0x80070020", fields.GetProperty("ExceptionHResults").GetString());
        foreach (string secret in new[] { source, "private-lock-source", "private-wrapper-message", "private-document-bytes" })
            Assert.DoesNotContain(secret, line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LockViolationInsideAggregateRetainsAllNumericCodesWithoutUsingMessages()
    {
        using var directory = new TemporaryLogs(); await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        sink.CreateLogger("FileSharing").LogError(new AggregateException("private-root",
            new System.ComponentModel.Win32Exception(33, "private-lock"), new UnauthorizedAccessException("private-denial")), "File cleanup failed");
        await sink.DisposeAsync();
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, value => value.Contains("File cleanup failed", StringComparison.Ordinal)));
        var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(33, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.Equal("33,5", fields.GetProperty("WindowsErrorCodes").GetString());
        Assert.Equal("LockViolation", fields.GetProperty("FileSharingIssue").GetString());
        Assert.DoesNotContain("private-", record.RootElement.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StructuredLogDrainsOnShutdownAndPreservesCorrelationAcrossAwait()
    {
        using var directory = new TemporaryLogs(); await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        var log = sink.CreateLogger("Test");
        var operation = Guid.NewGuid();
        using (log.BeginScope(new Dictionary<string, object> { { "OperationId", operation } }))
        {
            await Task.Yield();
            using (log.BeginScope(new Dictionary<string, object> { { "DatabaseOperationId", 42 } }))
                log.LogInformation(new EventId(17, "Completed"), "Finished with {Outcome} in {ElapsedMs} ms", "Completed", 5);
        }
        await sink.DisposeAsync(); Assert.Null(sink.LastWriteError); Assert.False(sink.ShutdownTimedOut);
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, x => x.Contains("Finished with", StringComparison.Ordinal)));
        var properties = record.RootElement.GetProperty("Properties");
        Assert.Equal(operation, properties.GetProperty("OperationId").GetGuid());
        Assert.Equal(42, properties.GetProperty("DatabaseOperationId").GetInt32());
        Assert.Equal(5, properties.GetProperty("ElapsedMs").GetInt32());
        Assert.Equal(sink.ApplicationInstanceId, properties.GetProperty("ApplicationInstanceId").GetGuid());
        Assert.Equal(TimeSpan.Zero, record.RootElement.GetProperty("Timestamp").GetDateTimeOffset().Offset);
    }
    [Fact]
    public async Task StandardLevelsAndLongestCategoryOverrideFilterBeforeWriting()
    {
        using var directory = new TemporaryLogs(); await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = directory.Path, Levels = new Dictionary<string, LogLevel> { { "Default", LogLevel.Trace }, { "Microsoft", LogLevel.Warning }, { "Microsoft.Special", LogLevel.Error } } });
        var log = sink.CreateLogger("Test");
        foreach (var level in Enum.GetValues<LogLevel>().Where(x => x != LogLevel.None)) log.Log(level, "level-{Level}", level);
        sink.CreateLogger("Microsoft.Noise").LogInformation("Noise must disappear");
        sink.CreateLogger("Microsoft.Special.Feature").LogWarning("Override must disappear");
        sink.CreateLogger("Microsoft.Special.Feature").LogError("Override error remains");
        Assert.False(log.IsEnabled(LogLevel.None)); await sink.DisposeAsync();
        Assert.Equal(6, directory.Lines.Count(x => x.Contains("level-{Level}", StringComparison.Ordinal)));
        Assert.Equal(2, directory.Lines.Count(x => x.Contains("must disappear", StringComparison.Ordinal)));
        Assert.Contains(directory.Lines, x => x.Contains("Override error remains", StringComparison.Ordinal));
    }
    [Fact]
    public async Task SensitiveScopesStateAndExceptionMessagesNeverReachJson()
    {
        using var directory = new TemporaryLogs(); await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false }); var log = sink.CreateLogger("Test");
        using (log.BeginScope(new Dictionary<string, object> { { "Password", "secret-password" }, { "ConnectionString", "secret-connection" } }))
            log.LogError(new InvalidOperationException("secret-exception", new ArgumentException("secret-inner")),
                "Failed {Token} {Query} {Body} {Document}", "secret-token", """
                    SELECT secret - query
                    """, "secret-body", new SecretObject());
        await sink.DisposeAsync(); string all = string.Join("\n", directory.Lines);
        foreach (string secret in new[] { "secret-password", "secret-connection", "secret-exception", "secret-inner", "secret-token", "secret-query", "secret-body", "secret-object" })
            Assert.DoesNotContain(secret, all, StringComparison.Ordinal);
        Assert.Contains("REDACTED", all); Assert.Contains("InvalidOperationException", all); Assert.Contains("ArgumentException", all);
    }
    [Fact]
    public async Task SharedDailyCollectionRetainsBothApplicationInstances()
    {
        using var directory = new TemporaryLogs(); await using var first = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false }); await using var second = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        first.CreateLogger("One").LogInformation("First instance"); second.CreateLogger("Two").LogInformation("Second instance");
        await first.DisposeAsync(); await second.DisposeAsync();
        Assert.Equal(2, Directory.GetFiles(directory.Path, "*.jsonl", SearchOption.AllDirectories).Length); Assert.NotEqual(first.FilePath, second.FilePath); Assert.Equal(4, directory.Lines.Length);
        Assert.Contains(directory.Lines, x => x.Contains(first.ApplicationInstanceId.ToString(), StringComparison.Ordinal));
        Assert.Contains(directory.Lines, x => x.Contains(second.ApplicationInstanceId.ToString(), StringComparison.Ordinal));
    }
    [Fact]
    public async Task FileSizeRotationAppliesRetentionAcrossSubsequentRuns()
    {
        using var directory = new TemporaryLogs(); var options = new DocViewLoggingOptions { Directory = directory.Path, FileSizeLimitBytes = 4096, RetainedFileCount = 2, QueueCapacity = 512 };
        for (int run = 0; run < 2; run++)
        {
            await using var sink = new JsonFileLoggerProvider(options); var log = sink.CreateLogger("Roll");
            for (int index = 0; index < 100; index++) log.LogInformation("Roll {Sequence} {Payload}", index, new string('x', 1000));
            await sink.DisposeAsync(); Assert.Equal(0, sink.DroppedCount); Assert.Null(sink.LastWriteError);
        }
        Assert.InRange(Directory.GetFiles(directory.Path, "*.jsonl", SearchOption.AllDirectories).Length, 2, 4);
        foreach (string line in directory.Lines) { using var parsed = JsonDocument.Parse(line); Assert.True(parsed.RootElement.TryGetProperty("Timestamp", out _)); }
    }
    [Fact]
    public async Task BlockedSinkCannotBlockProducerAndOverflowIsObservable()
    {
        using var directory = new TemporaryLogs(); using var blocked = new BlockingSink(); await using var sink = new JsonFileLoggerProvider(
            new DocViewLoggingOptions { Directory = directory.Path, QueueCapacity = 1 }, null, blocked);
        var log = sink.CreateLogger("Load"); log.LogInformation("Hold disk"); await blocked.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        await Task.Run(() => { for (int i = 0; i < 100; i++) log.LogInformation("Burst {Index}", i); }).WaitAsync(TimeSpan.FromSeconds(1));
        Assert.True(sink.DroppedCount > 0); blocked.Release.Set(); await sink.DisposeAsync(); Assert.False(sink.ShutdownTimedOut);
    }
    [Fact]
    public async Task ShutdownHasFiniteDeadlineAndLateSinkFailureRemainsObserved()
    {
        using var directory = new TemporaryLogs(); using var blocked = new BlockingSink(); await using var sink = new JsonFileLoggerProvider(
            new DocViewLoggingOptions { Directory = directory.Path, ShutdownTimeoutSeconds = 1 }, null, blocked);
        sink.CreateLogger("Close").LogInformation("Hold disk"); await blocked.Entered.Task.WaitAsync(TimeSpan.FromSeconds(3));
        try { await sink.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(3)); Assert.True(sink.ShutdownTimedOut); }
        finally { blocked.Release.Set(); await sink.DisposeAsync(); }
    }
    [Fact]
    public async Task SinkFailureIsCountedWithoutReplacingApplicationException()
    {
        using var directory = new TemporaryLogs(); await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path }, null, new FailingSink());
        sink.CreateLogger("Failure").LogError(new InvalidOperationException("original secret"), "Application failed");
        await sink.DisposeAsync(); Assert.True(sink.WriteFailureCount > 0); Assert.Equal(nameof(IOException), sink.LastWriteError);
    }
    [Theory]
    [InlineData("{\"Logging\":{\"QueueCapacity\":0}}")]
    [InlineData("{\"Logging\":{\"LogLevel\":null}}")]
    [InlineData("{\"Logging\":{\"QueueCapacity\":1,\"QueueCapacity\":2}}")]
    [InlineData("{\"Logging\":{\"Unknown\":true}}")]
    [InlineData("not-json")]
    public void InvalidConfigurationFallsBackWithoutLeakingValues(string json)
    {
        using var directory = new TemporaryLogs(); string file = System.IO.Path.Combine(directory.Path, "appsettings.json"); File.WriteAllText(file, json);
        var options = DocViewLoggingOptions.Load(file, _ => null); Assert.Contains("LoggingConfigurationInvalid", options.Issues);
        Assert.Equal(LogLevel.Information, options.Levels["Default"]); Assert.Equal(1024, options.QueueCapacity);
    }
    [Fact]
    public void ExplicitEnvironmentOverridesRetainCategoryPolicyAndRejectNetworkDirectory()
    {
        var options = DocViewLoggingOptions.Load("absent.json", key => key switch { "DOCVIEW_LOG_LEVEL" => "Debug", "DOCVIEW_LOG_DIRECTORY" => "\\\\server\\secret", _ => null });
        Assert.Equal(LogLevel.Debug, options.Levels["Default"]); Assert.Contains("LoggingDirectoryOverrideInvalid", options.Issues);
        Assert.DoesNotContain("secret", string.Join(",", options.Issues));
    }
    [Fact]
    public async Task UnavailableDirectoryDoesNotPreventStartupAndExposesSafeFailure()
    {
        using var directory = new TemporaryLogs(); string obstruction = System.IO.Path.Combine(directory.Path, "file-as-directory"); File.WriteAllText(obstruction, "fixture");
        await using var sink = new JsonFileLoggerProvider(obstruction); sink.CreateLogger("Startup").LogInformation("Application can start");
        await sink.DisposeAsync(); Assert.True(sink.WriteFailureCount > 0); Assert.Equal(nameof(IOException), sink.LastWriteError);
    }
    [Fact]
    public async Task RecoveredDirectoryWritesExplicitGapBeforeFollowingEvent()
    {
        using var directory = new TemporaryLogs(); string obstruction = System.IO.Path.Combine(directory.Path, "recoverable-journal");
        File.WriteAllText(obstruction, "owned fixture obstruction");
        await using var sink = new JsonFileLoggerProvider(obstruction);
        sink.CreateLogger("Fixture").LogInformation("Before recovery");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        while (sink.WriteFailureCount < 2) await Task.Delay(10, deadline.Token);
        File.Delete(obstruction); Directory.CreateDirectory(obstruction);
        sink.CreateLogger("Fixture").LogInformation("After recovery witness");
        await sink.DisposeAsync();
        string[] lines = Directory.EnumerateFiles(obstruction, "docview*.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).ToArray();
        int gap = Array.FindIndex(lines, x => x.Contains("CollectorGap", StringComparison.Ordinal));
        int witness = Array.FindIndex(lines, x => x.Contains("After recovery witness", StringComparison.Ordinal));
        Assert.True(gap >= 0 && witness > gap); Assert.True(sink.WriteFailureCount >= 2); Assert.False(sink.ShutdownTimedOut);
    }
    private sealed class SecretObject { public override string ToString() => "secret-object"; }
    private sealed class FailingSink : ILogEventSink { public void Emit(LogEvent value) => throw new IOException("secret-path"); }
    private sealed class BlockingSink : ILogEventSink, IDisposable
    {
        internal readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly ManualResetEventSlim Release = new();
        public void Emit(LogEvent value) { Entered.TrySetResult(); Release.Wait(); }
        public void Dispose() => Release.Dispose();
    }
    internal sealed class TemporaryLogs : IDisposable
    {
        internal string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "docview-log-test-" + Guid.NewGuid().ToString("N"));
        internal TemporaryLogs() => Directory.CreateDirectory(Path);
        internal string[] Lines => Directory.GetFiles(Path, "*.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines).ToArray();
        public void Dispose() => Directory.Delete(Path, true);
    }
}
