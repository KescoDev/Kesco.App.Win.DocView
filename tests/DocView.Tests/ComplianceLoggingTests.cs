using System.Collections.Concurrent;
using System.Text.Json;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;
using Serilog.Core;
using Serilog.Events;

namespace DocView.Tests;

/// <summary>Standard classified redaction and closed compatibility policy across common disk/console/email outputs.</summary>
public sealed partial class ComplianceLoggingTests
{
    [Fact]
    public async Task RenamedClassifiedValuesAreErasedEvenWhenNamedLikeApprovedOperationField()
    {
        using var directory = new LoggingTests.TemporaryLogs(); var console = new CaptureSink(); var mail = new CaptureMail();
        await using var provider = new JsonFileLoggerProvider(new() { Directory = directory.Path, DebugConsole = true, DisableAnonymization = false }, mail, testConsoleSink: console);
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var logger = factory.CreateLogger("Compliance");
        using (logger.BeginScope(new Dictionary<string, object> { { "UnrecognizedValue", "secret-scope" }, { "OperationId", Guid.NewGuid() } }))
        {
            PrivateRenamed(logger, "secret-renamed", "secret-approved-name", 42);
            DebugPrivate(logger, "secret-debug");
        }
        await provider.DisposeAsync(); string disk = string.Join("\n", directory.Lines);
        string terminal = string.Join("\n", console.Events.Select(x => x.RenderMessage() + string.Join(" ", x.Properties.Values)));
        string html = Assert.Single(mail.Reports).ToHtml();
        Assert.DoesNotContain("secret-", disk, StringComparison.Ordinal); Assert.DoesNotContain("secret-", terminal, StringComparison.Ordinal); Assert.DoesNotContain("secret-", html, StringComparison.Ordinal);
        Assert.Contains("42", disk, StringComparison.Ordinal); Assert.Contains("Debug private", terminal, StringComparison.Ordinal);
        Assert.DoesNotContain("Debug private", disk, StringComparison.Ordinal);
    }
    [Fact]
    public async Task UnknownFieldsAreDeniedRegardlessOfNameTypeOrScopeAndSafeIdentifiersRemain()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider); var logger = factory.CreateLogger("Compatibility");
        using (logger.BeginScope(new Dictionary<string, object> { { "ArbitraryContext", "secret-scope" } }))
            logger.LogInformation("Compatible {Value} {UnknownAmount} {DocumentId}", "secret-value", 987654m, 42);
        await provider.DisposeAsync(); using var record = JsonDocument.Parse(Assert.Single(directory.Lines, x => x.Contains("Compatible", StringComparison.Ordinal)));
        var properties = record.RootElement.GetProperty("Properties"); Assert.Equal("[REDACTED]", properties.GetProperty("Value").GetString());
        Assert.Equal("[REDACTED]", properties.GetProperty("UnknownAmount").GetString()); Assert.Equal("[REDACTED]", properties.GetProperty("ArbitraryContext").GetString());
        Assert.Equal(42, properties.GetProperty("DocumentId").GetInt32());
    }
    [Fact]
    public async Task TypedRuntimePolicyRetainsStableFieldsAndEventIdsThroughStandardFactory()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider);
        RuntimeDiagnosticEvents.LoggingPolicy(factory.CreateLogger("Runtime"), nameof(LogLevel.Warning), 14, true, false, false);
        RuntimeDiagnosticEvents.CachePolicy(factory.CreateLogger("Runtime"), false, 128L * 1024 * 1024, 8);
        await provider.DisposeAsync(); using var record = JsonDocument.Parse(Assert.Single(directory.Lines, x => x.Contains("Logging startup policy", StringComparison.Ordinal)));
        var properties = record.RootElement.GetProperty("Properties"); Assert.Equal("Warning", properties.GetProperty("MinimumLevel").GetString());
        Assert.Equal(14, properties.GetProperty("RetentionDays").GetInt32()); Assert.True(properties.GetProperty("SizeRolling").GetBoolean());
        Assert.Equal(1007, properties.GetProperty("EventId").GetProperty("Id").GetInt32());
    }
    [Fact]
    public async Task DirectProviderCannotPublishRawClassifiedStateWhenFactoryCompositionIsMissing()
    {
        using var directory = new LoggingTests.TemporaryLogs(); await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        PrivateRenamed(provider.CreateLogger("DirectProvider"), "secret-renamed", "secret-approved-name", 42);
        await provider.DisposeAsync(); Assert.DoesNotContain("secret-", string.Join("\n", directory.Lines), StringComparison.Ordinal);
    }
    [LoggerMessage(1990, LogLevel.Error, "Classified diagnostic {Value} {Operation} {DocumentId}")]
    private static partial void PrivateRenamed(ILogger logger, [PersonalLogData] string value, [ConfidentialLogData] string operation, int documentId);
    [LoggerMessage(1991, LogLevel.Debug, "Debug private {Value}")]
    private static partial void DebugPrivate(ILogger logger, [ConfidentialLogData] string value);
    private sealed class CaptureSink : ILogEventSink
    {
        internal readonly ConcurrentQueue<LogEvent> Events = new();
        public void Emit(LogEvent value) => Events.Enqueue(value);
    }
    private sealed class CaptureMail : IErrorEmailTransport
    {
        internal readonly ConcurrentQueue<ErrorEmailReport> Reports = new();
        public Task SendAsync(ErrorEmailReport report, CancellationToken cancellationToken) { Reports.Enqueue(report); return Task.CompletedTask; }
    }
}
