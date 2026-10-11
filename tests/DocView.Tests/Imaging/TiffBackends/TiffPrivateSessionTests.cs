using System.Diagnostics;
using System.Reflection;
using DocView.Imaging.Contracts;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;
using DocView.Application;

namespace DocView.Tests.Imaging.TiffBackends;

[Collection("Decoder processes")]
public sealed class TiffPrivateSessionTests
{
    [Fact]
    public async Task UnconfirmedTerminationStateRejectsReplacementUntilOwnedWorkerIsDrained()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-UnconfirmedSession-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "small.tif"); FixtureCorpus.WriteTiff(source, 64, 96, 1);
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"),
                NullLogger<ProcessPageRenderer>.Instance);
            await renderer.RenderPrivateAsync(new(source, 0, 48, 72, ExpectedBytes: new FileInfo(source).Length,
                ExpectedFormat: "TIF", ExpectedPages: 1), default);
            var type = typeof(ProcessPageRenderer);
            var field = type.GetField("process", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var owned = (Process)field.GetValue(renderer)!;
            using var observer = Process.GetProcessById(owned.Id);
            Assert.Equal(owned.StartTime.ToUniversalTime().Ticks, observer.StartTime.ToUniversalTime().Ticks);
            // Inject the cleanup outcome state, not an OS Kill failure or a foreign process.
            type.GetField("terminationUnconfirmed", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(renderer, true);
            var refusal = Assert.Throws<TargetInvocationException>(() =>
                type.GetMethod("EnsureStarted", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(renderer, null));
            Assert.IsType<IOException>(refusal.InnerException);
            Assert.Same(owned, field.GetValue(renderer)); Assert.False(observer.HasExited);
            await renderer.DisposeAsync();
            await observer.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); Assert.True(observer.HasExited);
            using var exclusive = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public async Task ActiveOwnedTransportCrashHasDefinedFailureAndNextRequestRestarts()
    {
        string root = Path.Combine(Path.GetTempPath(), "DocView-ActiveSessionCrash-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string source = Path.Combine(root, "small.tif"); FixtureCorpus.WriteTiff(source, 64, 96, 1);
            var logger = new StartSignalLogger();
            await using var renderer = new ProcessPageRenderer(Path.Combine(AppContext.BaseDirectory, "Worker", "DocView.Imaging.Worker.exe"), logger);
            // Select the existing CPU policy on this instance, avoiding shared environment state and automatic GPU retry.
            typeof(ProcessPageRenderer).GetField("forceCpu", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(renderer, 1);
            var request = new PageRequest(source, 0, 48, 72, ExpectedBytes: new FileInfo(source).Length, ExpectedFormat: "TIF", ExpectedPages: 1);
            var pending = renderer.RenderPrivateAsync(request, default);
            await logger.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var field = typeof(ProcessPageRenderer).GetField("process", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var owned = (Process)field.GetValue(renderer)!;
            Assert.False(pending.IsCompleted); int pid = owned.Id; long ticks = owned.StartTime.ToUniversalTime().Ticks;
            using var observed = Process.GetProcessById(pid);
            Assert.Equal(ticks, observed.StartTime.ToUniversalTime().Ticks);
            owned.Kill(); await observed.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            await Assert.ThrowsAsync<PreviewException>(() => pending.WaitAsync(TimeSpan.FromSeconds(5)));
            var recovered = await renderer.RenderPrivateAsync(request, default);
            Assert.Equal(new RenderSourceGeometry(64, 96, "Pixels", 0, 0), recovered.SourceGeometry);
            Assert.NotSame(owned, field.GetValue(renderer));
            await renderer.DisposeAsync();
            using var exclusive = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.None);
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class StartSignalLogger : ILogger<ProcessPageRenderer>
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
        { if (formatter(state, error).StartsWith("Decoder worker started:", StringComparison.Ordinal)) Started.TrySetResult(); }
    }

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
