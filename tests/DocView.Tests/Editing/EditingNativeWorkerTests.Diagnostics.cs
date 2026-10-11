using System.Text.Json;
using DocView.Infrastructure;
using DocView.ImagingFixtures;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed partial class EditingNativeWorkerTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ActualAnnotationRendererProducesAndForwardsCorrelatedWorkerStages(bool filtered)
    {
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = logs.Path, Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        var logger = logging.CreateLogger<ProcessEditingArtifactProvider>();
        string path = Path.Combine(directory, "producer.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "producer"),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(), logger, 1251);
        using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        Guid operation = Guid.NewGuid();
        using (DocView.Application.DiagnosticOperationScope.Begin(logger, operation))
        {
            var frame = await provider.RenderAsync(source, Page(source), null,
                new(filtered ? DocView.Domain.EditingAnnotationViewMode.Hidden : DocView.Domain.EditingAnnotationViewMode.All), 48, 72, default);
            Assert.Equal(48, frame.Width); Assert.Equal(72, frame.Height);
        }
        await sink.DisposeAsync();
        var stages = new List<string>(); Guid? command = null;
        foreach (var line in logs.Lines.Where(line => line.Contains("Worker timing", StringComparison.Ordinal)))
        {
            using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
            if (!fields.TryGetProperty("OperationId", out var parent) || parent.GetGuid() != operation) continue;
            Guid id = fields.GetProperty("CommandId").GetGuid(); command ??= id; Assert.Equal(command.Value, id);
            Assert.True(fields.GetProperty("Frequency").GetInt64() > 0);
            Assert.True(fields.GetProperty("StartTick").GetInt64() > 0);
            stages.Add(fields.GetProperty("Stage").GetString()!);
        }
        Assert.NotNull(command); Assert.Contains("WorkerTotal", stages); Assert.Contains("TransformResampleWithDecode", stages);
        Assert.Contains("ReadDecodeCombined", stages);
    }
    [Fact]
    public async Task LockedOwnedCopyRetainsCleanupOwnershipAndOriginalUntilExplicitRetry()
    {
        Assert.True(OperatingSystem.IsWindows());
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        string path = Path.Combine(directory, "private-original.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        byte[] hash = System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path));
        string workspace = Path.Combine(directory, "cleanup-sharing");
        await using var provider = new ProcessEditingArtifactProvider(workspace,
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(),
            logging.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        using var choice = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(choice.Selection, default);
        string ownedPath = Directory.GetFiles(workspace, "*.tif", SearchOption.AllDirectories).Single();
        using (var blocker = new FileStream(ownedPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            await Assert.ThrowsAnyAsync<Exception>(() => source.DisposeAsync().AsTask());
        Assert.True(File.Exists(ownedPath)); Assert.Equal(hash, System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path)));
        await source.DisposeAsync(); await provider.DisposeAsync(); Assert.False(File.Exists(ownedPath));
        Assert.Equal(hash, System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path)));
        await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("OwnedArtifactCleanupFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(source.Id, fields.GetProperty("ItemId").GetGuid());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.Equal("DeleteOwnedArtifact", fields.GetProperty("Step").GetString());
        Assert.DoesNotContain(ownedPath, line, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task LockedNativeImportPreservesWindowsCauseAcrossWorkerAndAllowsFreshReadAfterRelease()
    {
        Assert.True(OperatingSystem.IsWindows());
        using var logs = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = logs.Path });
        using var logging = DocViewLoggingComposition.CreateFactory(sink);
        string path = Path.Combine(directory, "private-locked-source.tif"); FixtureCorpus.WriteTiff(path, 64, 96, 1);
        byte[] hash = System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path));
        await using var provider = new ProcessEditingArtifactProvider(Path.Combine(directory, "sharing"),
            Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), new NoArchiveReads(),
            logging.CreateLogger<ProcessEditingArtifactProvider>(), 1251);
        Guid operation = Guid.NewGuid();
        using (DocView.Application.DiagnosticOperationScope.Begin(logging.CreateLogger("SharingRegression"), operation))
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
        using (var rejected = provider.RegisterImport(path))
            await Assert.ThrowsAsync<DocView.Application.DocumentContentException>(() => provider.OpenImportAsync(rejected.Selection, default));
        using var retry = provider.RegisterImport(path);
        await using var source = await provider.OpenImportAsync(retry.Selection, default);
        Assert.Single(source.NativePages); await source.DisposeAsync(); await provider.DisposeAsync();
        Assert.Equal(hash, System.Security.Cryptography.SHA256.HashData(await File.ReadAllBytesAsync(path)));
        await sink.DisposeAsync();
        string line = Assert.Single(logs.Lines, value => value.Contains("EditingSourceFileFailure", StringComparison.Ordinal));
        using var record = JsonDocument.Parse(line); var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(operation, fields.GetProperty("OperationId").GetGuid());
        Assert.Equal(32, fields.GetProperty("WindowsErrorCode").GetInt32());
        Assert.Equal("SharingViolation", fields.GetProperty("FileSharingIssue").GetString());
        Assert.Contains("SourcePreparationFailureException", line);
        Assert.DoesNotContain("private-locked-source", line); Assert.DoesNotContain(path, line, StringComparison.OrdinalIgnoreCase);
    }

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
