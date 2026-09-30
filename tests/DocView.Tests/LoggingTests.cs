using System.Text.Json;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class LoggingTests
{
    [Fact]
    public async Task StructuredLogDrainsOnShutdownAndPreservesCorrelation()
    {
        string directory = Path.Combine(Path.GetTempPath(), "docview-log-test-" + Guid.NewGuid().ToString("N"));
        var sink = new JsonFileLoggerProvider(directory);
        try
        {
            var log = sink.CreateLogger("Test");
            using (log.BeginScope(new Dictionary<string, object> { ["OperationId"] = "test-operation" }))
                log.LogInformation("Finished with {Outcome} in {ElapsedMs} ms", "Completed", 5);
            await sink.DisposeAsync();
            Assert.Null(sink.LastWriteError);
            using var record = JsonDocument.Parse(Assert.Single(await File.ReadAllLinesAsync(sink.FilePath)));
            Assert.Equal("test-operation", record.RootElement.GetProperty("Context").GetProperty("OperationId").GetString());
            Assert.Equal(5, record.RootElement.GetProperty("Context").GetProperty("ElapsedMs").GetInt32());
        }
        finally { await sink.DisposeAsync(); if (File.Exists(sink.FilePath)) File.Delete(sink.FilePath); if (Directory.Exists(directory)) Directory.Delete(directory); }
    }
}
