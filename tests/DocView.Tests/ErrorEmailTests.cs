using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Production gate, complete safe HTML stacks and bounded delivery policy without a real SMTP server/mailbox.</summary>
public sealed class ErrorEmailTests
{
    [Fact]
    public async Task CommonProviderCollectsLocallyAndMailsFullExceptionStackOnlyOnce()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var transport = new RecordingTransport();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false }, transport);
        var log = sink.CreateLogger("DocumentUseCase"); Exception error; try { ThrowDeep(30); throw new Exception(); } catch (Exception caught) { error = caught; }
        var operation = Guid.NewGuid();
        using (log.BeginScope(new Dictionary<string, object> { { "OperationId", operation }, { "Body", "secret-content" } }))
        {
            log.LogError(new EventId(200), error, "Document operation failed"); log.LogError(new EventId(200), error, "Document operation failed");
            log.LogWarning("Warning stays local");
        }
        await sink.DisposeAsync(); var report = Assert.Single(transport.Reports);
        Assert.Equal("DocumentUseCase", report.Category); Assert.Equal(operation.ToString(), report.Context["OperationId"]);
        Assert.Equal("[REDACTED]", report.Context["Body"]); Assert.Equal(sink.ApplicationInstanceId.ToString(), report.Context["ApplicationInstanceId"]);
        Assert.True(report.FullStack.Split(nameof(ThrowDeep)).Length > 20); Assert.DoesNotContain("secret-exception", report.ToHtml());
        Assert.Equal(1, sink.EmailSentCount); Assert.Equal(1, sink.EmailSuppressedCount);
        Assert.Equal(2, directory.Lines.Count(x => x.Contains("Document operation failed", StringComparison.Ordinal)));
    }
    [Fact]
    public void HtmlEncodesContextAndStackWithoutRemoteResources()
    {
        var report = new ErrorEmailReport(Guid.NewGuid(), DateTimeOffset.UtcNow, "<script>bad</script>", LogLevel.Error, 42, "<img src='remote'>",
            new Dictionary<string, string> { { "<key>", "<value>" } }, "<stack>&"); string html = report.ToHtml();
        Assert.DoesNotContain("<script>", html); Assert.DoesNotContain("<img", html); Assert.Contains("&lt;stack&gt;&amp;", html);
        Assert.Contains("&lt;key&gt;", html); Assert.Contains("&lt;value&gt;", html);
    }
    [Fact]
    public void SharedErrorLetterUsesLegacyLayoutAndSeparateSafeExceptionBlocks()
    {
        var state = SafeLogState.Create(new Dictionary<string, object?> { { "{OriginalFormat}", "Archive save failed" } }, new LoggerExternalScopeProvider(), null);
        var report = ErrorEmailReport.Capture("DocView.Save", LogLevel.Error, new(2317), state,
            new InvalidOperationException("secret provider message", new IOException("secret path and credentials")));
        string html = report.ToHtml();
        Assert.Contains("font-family: Verdana", html); Assert.Contains("#800000", html); Assert.Contains("#FFFFCC", html);
        Assert.Contains("id=\"CommonInfo\"", html); Assert.Contains("id=\"trace\"", html); Assert.Contains("class=\"head\"", html);
        Assert.Equal(2, report.Exceptions.Count); Assert.Contains(nameof(InvalidOperationException), html); Assert.Contains(nameof(IOException), html);
        Assert.Contains("0x", html); Assert.DoesNotContain("secret", html);
        Assert.StartsWith("Error [DocView]DocView.Save:", report.Subject);
    }
    [Fact]
    public void LegacySubjectKeeps254CharacterBoundAndCannotInjectMailHeaders()
    {
        var report = new ErrorEmailReport(Guid.NewGuid(), DateTimeOffset.UtcNow, "DocView\r\nBcc: bad", LogLevel.Error, 1,
            new string('A', 1000), new Dictionary<string, string>(), "");
        Assert.Equal(254, report.Subject.Length); Assert.DoesNotContain('\r', report.Subject); Assert.DoesNotContain('\n', report.Subject);
    }
    [Fact]
    public async Task RepeatAndRateWindowsAdvanceOnlyOnEvents()
    {
        var transport = new RecordingTransport(); var clock = new ManualClock(); await using var queue = new ProductionErrorEmailQueue(transport, NullLogger.Instance, clock);
        var safe = SafeLogState.Create(new Dictionary<string, object?> { { "{OriginalFormat}", "Failed" } }, new LoggerExternalScopeProvider(), null);
        void Publish(int id) => queue.Publish("Test", LogLevel.Error, new(id), safe, null, Guid.Empty);
        Publish(1); Publish(1); Publish(2); Publish(3); Publish(4); Assert.Equal(2, queue.Suppressed);
        clock.Advance(TimeSpan.FromMinutes(1)); Publish(4); Publish(1); Assert.Equal(3, queue.Suppressed);
        clock.Advance(TimeSpan.FromMinutes(10)); Publish(1); await queue.DisposeAsync();
        Assert.Equal(5, transport.Reports.Count); Assert.Equal(5, queue.Sent);
    }
    [Fact]
    public async Task DeliveryFailureIsLocalWarningAndNeverAutomaticallyRetried()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var transport = new RecordingTransport(fail: true);
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false }, transport);
        sink.CreateLogger("Application").LogCritical(new InvalidOperationException("secret"), "Fatal operation"); await sink.DisposeAsync();
        Assert.Single(transport.Reports); Assert.Equal(1, sink.EmailFailureCount);
        Assert.Contains(directory.Lines, x => x.Contains("Support diagnostic delivery failed", StringComparison.Ordinal));
        Assert.DoesNotContain(directory.Lines, x => x.Contains("secret-smtp", StringComparison.Ordinal));
    }
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TransportDeadlineOrShutdownCancelsOwnedAttempt(bool closeImmediately)
    {
        var transport = new WaitingTransport(); await using var queue = new ProductionErrorEmailQueue(transport, NullLogger.Instance,
            sendDeadline: TimeSpan.FromMilliseconds(40), shutdownDeadline: TimeSpan.FromMilliseconds(30));
        var state = SafeLogState.Create(new Dictionary<string, object?> { { "{OriginalFormat}", "Failed" } }, new LoggerExternalScopeProvider(), null);
        queue.Publish("Test", LogLevel.Error, new(1), state, null, Guid.Empty); await transport.Started.Task.WaitAsync(TimeSpan.FromSeconds(2));
        if (!closeImmediately) await transport.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); Assert.Equal(1, queue.Failed); Assert.Equal(1, transport.Attempts);
    }
    [Fact]
    public async Task IgnoredCancellationCannotHangShutdownOrLaunchAnotherSend()
    {
        var transport = new IgnoringTransport(); await using var queue = new ProductionErrorEmailQueue(transport, NullLogger.Instance,
            sendDeadline: TimeSpan.FromMilliseconds(30), shutdownDeadline: TimeSpan.FromMilliseconds(30));
        var state = SafeLogState.Create(new Dictionary<string, object?> { { "{OriginalFormat}", "Failed" } }, new LoggerExternalScopeProvider(), null);
        queue.Publish("Test", LogLevel.Error, new(1), state, null, Guid.Empty); queue.Publish("Test", LogLevel.Error, new(2), state, null, Guid.Empty);
        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); Assert.Equal(1, transport.Attempts); Assert.Equal(1, queue.Rejected);
        transport.Completion.TrySetException(new IOException("late safe failure"));
    }
    [Theory]
    [InlineData(null, false)]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    public void ExplicitProductionGateIsRequired(string? environment, bool expected)
    {
        using var directory = new LoggingTests.TemporaryLogs(); string file = Path.Combine(directory.Path, "config.json");
        File.WriteAllText(file, """{"Logging":{"ErrorMail":{"Enabled":true,"Host":"smtp.example.org","Port":587,"Security":"StartTls","From":"app@example.org","To":["support@example.org"]}}}""");
        var options = DocViewLoggingOptions.Load(file, key => key == "DOCVIEW_ENVIRONMENT" ? environment : null);
        Assert.Equal(expected, options.ErrorMail is not null); Assert.Empty(options.Issues);
    }
    [Theory]
    [InlineData("None")]
    [InlineData("Auto")]
    [InlineData("StartTlsWhenAvailable")]
    public void OpportunisticOrPlaintextSecurityDisablesNotification(string security)
    {
        using var directory = new LoggingTests.TemporaryLogs(); string file = Path.Combine(directory.Path, "config.json");
        File.WriteAllText(file, """{"Logging":{"ErrorMail":{"Enabled":true,"Host":"smtp.example.org","Security":"SECURITY","From":"app@example.org","To":["support@example.org"]}}}""".Replace("SECURITY", security, StringComparison.Ordinal));
        var options = DocViewLoggingOptions.Load(file, key => key == "DOCVIEW_ENVIRONMENT" ? "Production" : null);
        Assert.Null(options.ErrorMail); Assert.Contains("ProductionErrorMailConfigurationInvalid", options.Issues);
    }
    [Theory]
    [InlineData("null", "[]")]
    [InlineData("\"smtp.example.org\"", "null")]
    [InlineData("\"smtp.example.org\"", "[null]")]
    public void NullMailFieldsDoNotCrashLoggingConfiguration(string host, string recipients)
    {
        using var directory = new LoggingTests.TemporaryLogs(); string file = Path.Combine(directory.Path, "config.json");
        File.WriteAllText(file, """{"Logging":{"ErrorMail":{"Enabled":true,"Host":HOST,"From":"app@example.org","To":RECIPIENTS}}}""".Replace("HOST", host, StringComparison.Ordinal).Replace("RECIPIENTS", recipients, StringComparison.Ordinal));
        var options = DocViewLoggingOptions.Load(file, key => key == "DOCVIEW_ENVIRONMENT" ? "Production" : null); Assert.Null(options.ErrorMail); Assert.NotEmpty(options.Issues);
    }
    [Fact]
    public void AggregateReportPreservesEveryCauseAndRejectsOversizedChain()
    {
        var state = SafeLogState.Create(new Dictionary<string, object?> { { "{OriginalFormat}", "Failed" } }, new LoggerExternalScopeProvider(), null);
        var report = ErrorEmailReport.Capture("Test", LogLevel.Error, new(1), state, new AggregateException(new IOException("secret"), new ArgumentException("secret")));
        Assert.Contains(nameof(IOException), report.FullStack); Assert.Contains(nameof(ArgumentException), report.FullStack);
        Assert.Throws<InvalidDataException>(() => ErrorEmailReport.Capture("Test", LogLevel.Error, new(1), state, new AggregateException(Enumerable.Range(0, 257).Select(_ => new Exception()))));
    }
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.NoOptimization)]
    private static void ThrowDeep(int depth) { if (depth == 0) throw new InvalidOperationException("secret-exception"); ThrowDeep(depth - 1); GC.KeepAlive(depth); }
    private sealed class RecordingTransport(bool fail = false) : IErrorEmailTransport
    {
        internal readonly ConcurrentQueue<ErrorEmailReport> Reports = new();
        public Task SendAsync(ErrorEmailReport report, CancellationToken token) { Reports.Enqueue(report); return fail ? Task.FromException(new IOException("secret-smtp")) : Task.CompletedTask; }
    }
    private sealed class ManualClock : TimeProvider
    {
        private DateTimeOffset now = new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero); public override DateTimeOffset GetUtcNow() => now;
        internal void Advance(TimeSpan value) => now += value;
    }
    private sealed class WaitingTransport : IErrorEmailTransport
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously), Cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Attempts;
        public async Task SendAsync(ErrorEmailReport report, CancellationToken token)
        { Attempts++; Started.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); } finally { Cancelled.TrySetResult(); } }
    }
    private sealed class IgnoringTransport : IErrorEmailTransport
    {
        internal readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously); internal int Attempts;
        public Task SendAsync(ErrorEmailReport report, CancellationToken token) { Attempts++; return Completion.Task; }
    }
}
