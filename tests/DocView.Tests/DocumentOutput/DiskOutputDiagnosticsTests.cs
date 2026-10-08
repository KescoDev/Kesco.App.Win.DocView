using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests.DocumentOutput;

/// <summary>Actual common sink correlation/privacy for failed publication and retained cleanup; no real server writes.</summary>
public sealed class DiskOutputDiagnosticsTests
{
    [Fact]
    public async Task LostPublicationAndCleanupFaultKeepOriginalOperationStageAndItemInCommonJournal()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(directory.Path);
        using var factory = new LoggerFactory([sink]); var nested = factory.CreateLogger("Fake.Publisher");
        bool failCleanup = true;
        var publisher = new FakePublisher
        {
            Configure = lease =>
            {
                lease.Publish = (_, _, _) =>
                {
                    nested.LogInformation(new EventId(3981), "Native test publisher reached {Step}", "Dispatch");
                    return ValueTask.FromException<DiskPublicationOutcome>(new IOException("secret destination credentials"));
                };
                lease.Release = _ => failCleanup ? ValueTask.FromException(new IOException("secret cleanup path")) : ValueTask.CompletedTask;
            }
        };
        var request = OutputFixtures.Request();
        await using (var output = new DiskOutputWorkflow(new FakeArtifacts(), publisher, new FakeFacts(), logger: factory.CreateLogger<DiskOutputWorkflow>()))
        {
            var result = await output.ExecuteAsync(request);
            Assert.Equal(DiskOutputStatus.Unknown, Assert.Single(result.Items).Publication.Status);
            Assert.Equal(DiskOutputOwnerState.Quarantined, output.State);
            failCleanup = false;
            Assert.Equal(DiskOutputIssue.None, (await output.RecoverCleanupAsync()).Issue);
            Assert.Equal(1, publisher.Leases[0].Publishes);
        }
        await sink.DisposeAsync(); string all = string.Join('\n', directory.Lines);
        Assert.Contains("Publication", all); Assert.Contains("DestinationCleanup", all); Assert.Contains("Unknown", all);
        Assert.Contains("cleanup recovery ended", all);
        Assert.DoesNotContain("secret destination", all); Assert.DoesNotContain("secret cleanup", all);
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("Native test publisher reached", StringComparison.Ordinal)));
        Assert.Equal(request.OperationId, record.RootElement.GetProperty("Properties").GetProperty("OperationId").GetGuid());
        Assert.Contains(directory.Lines, line => line.Contains(request.Plan.Items[0].ReviewedFacts.ItemId.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public async Task BrokenScopeAndEventLoggerCannotTurnPublishedFileIntoFailureOrLoseCleanup()
    {
        var source = new FakeArtifacts(); var publisher = new FakePublisher();
        await using var output = new DiskOutputWorkflow(source, publisher, new FakeFacts(), logger: new BrokenLogger());
        var result = await output.ExecuteAsync(OutputFixtures.Request());
        Assert.Single(result.PublishedFiles); Assert.Equal(1, source.Leases[0].Releases); Assert.Equal(1, publisher.Leases[0].Releases);
    }

    private sealed class BrokenLogger : ILogger<DiskOutputWorkflow>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => throw new IOException("Synthetic sink failure.");
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter) =>
            throw new IOException("Synthetic sink failure.");
    }
}
