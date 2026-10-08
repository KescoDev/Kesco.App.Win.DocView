using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Tests.Printing;

public sealed class NativeDeviceDiagnosticsTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeWorkerRefusalOrActualLaunchFaultPreservesCorrelationAndSafeCauseWithoutCommandValues(bool actualLaunch)
    {
        using var directory = new LoggingTests.TemporaryLogs();
        await using var sink = new JsonFileLoggerProvider(directory.Path);
        using var factory = new LoggerFactory([sink]);
        string executable = actualLaunch ? Path.Combine(directory.Path, "private-worker-path.exe") : "relative.exe";
        var worker = new NativePrintProcess(executable, factory.CreateLogger<NativePrintProcess>());
        Guid intent = Guid.NewGuid();
        var failure = await Assert.ThrowsAsync<DeliveryRefusalException>(async () => await worker.ExecuteAsync(
            new("surface", "private-printer-label", intent, 7, Directory: "private-source-directory"), default));
        Assert.Equal(DeliveryIssue.Unavailable, failure.Issue);
        await sink.DisposeAsync();
        string all = string.Join('\n', directory.Lines);
        Assert.DoesNotContain("private-worker-path", all); Assert.DoesNotContain("private-printer-label", all);
        Assert.DoesNotContain("private-source-directory", all);
        var lines = directory.Lines.Where(line => line.Contains("Native device", StringComparison.Ordinal)).ToArray();
        Assert.True(lines.Length >= 2);
        Guid? request = null;
        foreach (var line in lines)
        {
            using var entry = JsonDocument.Parse(line);
            var fields = entry.RootElement.GetProperty("Properties");
            Assert.Equal(intent, fields.GetProperty("OperationId").GetGuid());
            Guid observed = fields.GetProperty("RequestId").GetGuid();
            if (request is null) request = observed; else Assert.Equal(request, observed);
        }
        Assert.Equal(actualLaunch, all.Contains("Native device transport failed", StringComparison.Ordinal));
        if (actualLaunch) Assert.Contains(nameof(System.ComponentModel.Win32Exception), all);
        Assert.Null(sink.LastWriteError); Assert.False(sink.ShutdownTimedOut);
    }
}
