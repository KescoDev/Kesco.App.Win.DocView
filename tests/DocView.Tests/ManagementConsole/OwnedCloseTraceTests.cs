using System.Text.Json;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class OwnedCloseTraceTests
{
    [Fact]
    public async Task ProtectedLogRetainsTypedCloseIdentityButRejectsPayloadUnderThoseNames()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions
            { Directory = directory.Path, DisableAnonymization = false });
        using var factory = DocViewLoggingComposition.CreateFactory(provider);
        var logger = factory.CreateLogger("OwnedCloseTrace"); var lifecycle = Guid.NewGuid();
        logger.LogDebug(new EventId(1391, "DocumentCloseLifecycle"),
            "Owned {Phase} {LifecycleId} {WindowHandle} {ProcessStartUtcTicks} {MonotonicTicks} {Closing} {AllowClose} {Cancelled}",
            "ClosingEntered", lifecycle, 123456L, 639273498238937511L, 2144268127244L, true, false, true);
        logger.LogDebug(new EventId(1392), "Untrusted {Phase} {LifecycleId} {WindowHandle}",
            "password=synthetic-close-marker", "synthetic-close-marker", "synthetic-close-marker");
        await provider.DisposeAsync();
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, x => x.Contains("DocumentCloseLifecycle")));
        var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(lifecycle, fields.GetProperty("LifecycleId").GetGuid());
        Assert.Equal("ClosingEntered", fields.GetProperty("Phase").GetString());
        Assert.Equal(123456, fields.GetProperty("WindowHandle").GetInt64());
        Assert.True(fields.GetProperty("Closing").GetBoolean());
        Assert.DoesNotContain("synthetic-close-marker", string.Join("\n", directory.Lines));
    }
}
