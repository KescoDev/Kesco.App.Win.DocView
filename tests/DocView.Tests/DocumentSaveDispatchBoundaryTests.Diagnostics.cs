using System.Text.Json;
using DocView.Infrastructure;
using DocView.Domain;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed partial class DocumentSaveDispatchBoundaryTests
{
    [Fact]
    public async Task SaveAndRecoveryShareOriginalCorrelationWithNestedProvidersWithoutAnotherDispatch()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(directory.Path);
        using var factory = new LoggerFactory([sink]);
        var provider = factory.CreateLogger("Fake.NativeProvider");
        var ports = new Ports { Observe = step => provider.LogInformation(new EventId(3980), "Native test boundary {Step}", step) };
        var request = Request();
        await using (var saves = ports.Coordinator(factory.CreateLogger<DocumentSaveCoordinator>()))
        {
            var result = await saves.SubmitAsync(request, default);
            Assert.Equal(DocumentSaveOutcome.OutcomeUnknown, result.Outcome);
            await saves.RecoverAsync(request.OperationId, default);
            Assert.Equal(1, ports.Dispatches);
        }
        await sink.DisposeAsync();
        var nested = directory.Lines.Where(line => line.Contains("Native test boundary", StringComparison.Ordinal)).ToArray();
        Assert.Equal(2, nested.Length);
        foreach (string line in nested)
        {
            using var entry = JsonDocument.Parse(line);
            Assert.Equal(request.OperationId, entry.RootElement.GetProperty("Properties").GetProperty("OperationId").GetGuid());
        }
        string all = string.Join('\n', directory.Lines);
        Assert.Contains("DispatchIntent", all); Assert.Contains("OutcomeUnknown", all); Assert.Contains("Recover", all);
        Assert.DoesNotContain("Synthetic lost response", all);
        Assert.Null(sink.LastWriteError); Assert.False(sink.ShutdownTimedOut);
    }
}
