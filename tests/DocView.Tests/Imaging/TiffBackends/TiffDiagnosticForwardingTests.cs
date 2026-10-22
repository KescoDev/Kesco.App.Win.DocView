using System.Text.Json;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests;

public sealed class TiffDiagnosticForwardingTests
{
    [Fact]
    public async Task PerimeterObservationsReachProtectedLogWithoutRasterOrPath()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions
        { Directory = directory.Path, DisableAnonymization = false, Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug } });
        Guid generation = Guid.NewGuid();
        var edges = new FrameEdgeAccumulator(43, 31, 172); edges.Observe(0, 0, 43, 31, (_, _) => 0xff000000);
        var diagnostic = new TiffRequestDiagnostics(1, Guid.NewGuid().ToString("N"), 10_000_000,
            new("Native", "test", 1, true, []), [], [])
        { Edges = new(generation, 2, 1, new(0, 0, 43, 31), "Exact", false, [new("DecodedSourceRgba", edges.Snapshot())]) };
        TiffDiagnosticLogging.Write(provider.CreateLogger("EdgeForwarding"), diagnostic);
        await provider.DisposeAsync();
        using var line = JsonDocument.Parse(Assert.Single(directory.Lines, value => value.Contains("TIFF edge aggregate", StringComparison.Ordinal)));
        var fields = line.RootElement.GetProperty("Properties");
        Assert.Equal(generation, fields.GetProperty("SourceGeneration").GetGuid());
        Assert.Equal(43, fields.GetProperty("BottomDark").GetInt32()); Assert.Equal(31, fields.GetProperty("RightObserved").GetInt32());
        Assert.True(fields.GetProperty("Complete").GetBoolean());
        Assert.DoesNotContain(directory.Lines, value => value.Contains("base64", StringComparison.OrdinalIgnoreCase) || value.Contains("FilePath", StringComparison.Ordinal));
    }
    [Fact]
    public async Task FailurePassportReachesProtectedInformationJsonAsScalarsWithoutDocumentPayload()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = directory.Path, DisableAnonymization = false });
        var logger = provider.CreateLogger("EditingWorkerTransport");
        var diagnostics = new TiffRequestDiagnostics(1, Guid.NewGuid().ToString("N"), 10_000_000,
            new("Native", "LIBTIFF Version test", 1, true, ["LZW"]), [], [])
        {
            Structure = new(1000, "LittleEndian", 42, false, 8, 0, 8, 2,
                [new(256, 4, 1, 64, [64]), new(32932, 7, 24, 500, [])], 2, 0, false, "SelectedDirectoryCaptured")
        };
        TiffDiagnosticLogging.Write(logger, diagnostics, true);
        TiffDiagnosticLogging.Failure(logger, new("WangEnvelope", "EnvelopeRejected", "InvalidLength", CodePage: 0)
        { Backend = "Native", HResult = -1, CodePageSource = "Unknown", WangBounds = new(8, 24, 2, -1, null, 0, "DescriptorPositiveAndWithinRemainingMinus8") });
        await provider.DisposeAsync();
        using var structure = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("TIFF structure", StringComparison.Ordinal)));
        var fields = structure.RootElement.GetProperty("Properties");
        Assert.Equal(1000, fields.GetProperty("FileBytes").GetInt64());
        Assert.Equal("LittleEndian", fields.GetProperty("ByteOrder").GetString());
        Assert.Equal(2, fields.GetProperty("CapturedEntries").GetInt32());
        using var bounds = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("Wang refusal rule", StringComparison.Ordinal)));
        Assert.Equal(-1, bounds.RootElement.GetProperty("Properties").GetProperty("DescriptorBytes").GetInt32());
        Assert.Contains(directory.Lines, line => line.Contains("DescriptorPositiveAndWithinRemainingMinus8"));
        Assert.DoesNotContain(directory.Lines, line => line.Contains("[DocView.Imaging.Contracts."));
        Assert.DoesNotContain(directory.Lines, line => line.Contains("pixels", StringComparison.OrdinalIgnoreCase));
    }
    [Fact]
    public async Task ProtectedFileRetainsWorkerClockAndParentRequestWithoutClaimingWholeActionCoverage()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions
        {
            Directory = directory.Path, DisableAnonymization = false,
            Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Debug }
        });
        var logger = provider.CreateLogger("EditingWorkerTransport");
        var parent = Guid.NewGuid(); var request = Guid.NewGuid(); var command = Guid.NewGuid();
        var diagnostics = new TiffRequestDiagnostics(1, command.ToString("N"), 10_000_000,
            new("Managed", "test", null, true, []), [new("Decode", 100, 20, 1, "InclusiveWall")], [])
        {
            LibraryCalls = new("Stopwatch", [new("LibTiffNET", 101, 12, "Returned")], 3, 2, false,
                "SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction")
        };
        using (logger.BeginScope(new Dictionary<string, object>
        { ["OperationId"] = parent, ["RequestId"] = request })) TiffDiagnosticLogging.Write(logger, diagnostics);
        await provider.DisposeAsync();
        using var record = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("Direct-library call", StringComparison.Ordinal)));
        var fields = record.RootElement.GetProperty("Properties");
        Assert.Equal(parent, fields.GetProperty("OperationId").GetGuid());
        Assert.Equal(request, fields.GetProperty("RequestId").GetGuid());
        Assert.Equal(command, fields.GetProperty("CommandId").GetGuid());
        Assert.Equal(101, fields.GetProperty("StartTick").GetInt64());
        Assert.Equal(12, fields.GetProperty("DurationTicks").GetInt64());
        Assert.Equal(10_000_000, fields.GetProperty("Frequency").GetInt64());
        using var capture = JsonDocument.Parse(Assert.Single(directory.Lines, line => line.Contains("Direct-library capture", StringComparison.Ordinal)));
        var summary = capture.RootElement.GetProperty("Properties");
        Assert.Equal(2, summary.GetProperty("DroppedCount").GetInt32());
        Assert.False(summary.GetProperty("Matches").GetBoolean());
        Assert.Contains("NotWholeAction", summary.GetProperty("Mode").GetString());
    }
}
