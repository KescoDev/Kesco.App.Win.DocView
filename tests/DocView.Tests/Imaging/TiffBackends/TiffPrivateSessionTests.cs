using System.Diagnostics;
using System.Reflection;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests.Imaging.TiffBackends;

[Collection("Decoder processes")]
public sealed class TiffPrivateSessionTests
{
    [Fact]
    public async Task SealedPrivateRequestsReuseOwnedWorkerRestartAfterOwnedCrashAndDrainOnClose()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-PrivateSession-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "small.tif"); FixtureCorpus.WriteTiff(source, 64, 96, 1);
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                NullLogger<ProcessPageRenderer>.Instance);
            var request = new PageRequest(source, 0, 48, 72, ExpectedBytes: new FileInfo(source).Length, ExpectedFormat: "TIF", ExpectedPages: 1);
            var firstFrame = await renderer.RenderPrivateAsync(request, default);
            var field = typeof(ProcessPageRenderer).GetField("process", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var first = (Process)field.GetValue(renderer)!; var firstStart = first.StartTime.ToUniversalTime().Ticks;
            var warm = await renderer.RenderPrivateAsync(request, default);
            Assert.Same(first, field.GetValue(renderer)); Assert.Equal(firstFrame.Pixels, warm.Pixels);
            // The actual retained process object was created by this renderer; no name/PID-wide kill lookup.
            first.Kill(); await first.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            var recovered = await renderer.RenderPrivateAsync(request, default);
            var next = (Process)field.GetValue(renderer)!;
            Assert.NotSame(first, next); Assert.NotEqual(firstStart, next.StartTime.ToUniversalTime().Ticks);
            Assert.Equal(firstFrame.Pixels, recovered.Pixels);
            using var observed = Process.GetProcessById(next.Id);
            Assert.Equal(next.StartTime.ToUniversalTime().Ticks, observed.StartTime.ToUniversalTime().Ticks);
            await renderer.DisposeAsync(); await observed.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            Assert.True(observed.HasExited);
            using var exclusive = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        finally { Directory.Delete(root, true); }
    }
}
