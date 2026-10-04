using System.Text.Json;
using DocView.Infrastructure;
using DocView.ImagingFixtures;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Fact]
    public async Task ExitedNativeWorkersRetainActualPeakCountersThroughCommonRedaction()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions
        {
            Directory = logs.Path,
            Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug }
        });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        string path = Path.Combine(directory, "private-synthetic-source.tif");
        FixtureCorpus.WriteTiff(path, 64, 96, 1);
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "metrics"),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
            new NoArchiveReads(), factory.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        var frame = await provider.RenderAsync(source, Page(source), null, new(), 96, 96, default);
        Assert.NotEmpty(frame.Pixels);
        await source.DisposeAsync();
        await provider.DisposeAsync();
        await sink.DisposeAsync();
        var counters = logs.Lines.Where(line => line.Contains("Editing worker resources:", StringComparison.Ordinal)).ToArray();
        Assert.True(counters.Length >= 2, "Real inspection and rendering workers must each finish and report their counters.");
        foreach (string line in counters)
        {
            using var record = JsonDocument.Parse(line);
            var properties = record.RootElement.GetProperty("Properties");
            Assert.Equal(2203, properties.GetProperty("EventId").GetProperty("Id").GetInt32());
            Assert.True(properties.GetProperty("MetricsAvailable").GetBoolean());
            Assert.InRange(properties.GetProperty("PeakWorkingSetBytes").GetInt64(), 1, long.MaxValue);
            Assert.InRange(properties.GetProperty("PeakCommittedBytes").GetInt64(), 1, long.MaxValue);
            Assert.InRange(properties.GetProperty("CpuMs").GetInt64(), 0, long.MaxValue);
            Assert.DoesNotContain("[REDACTED]", properties.GetProperty("Mode").GetString()!);
        }
        Assert.DoesNotContain(logs.Lines, line => line.Contains("private-synthetic-source", StringComparison.Ordinal)
            || line.Contains(directory, StringComparison.OrdinalIgnoreCase));
    }
}
