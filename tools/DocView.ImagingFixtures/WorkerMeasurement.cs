using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.ImagingFixtures;

/// <summary>Exercises the production process/IPC/job on the synthetic archive, recording timings, memory, cancellation and file integrity.</summary>
/// <remarks>Report and source files stay outside Git. This measures warm filesystem access, not a cold-cache disk benchmark.</remarks>
public static class WorkerMeasurement
{
    /// <summary>Reads first/last/middle pages, cancels after sending a real request, then traverses all 200 pages and verifies shutdown.</summary>
    public static async Task RunAsync(string executable, string archive, int imageId, string reportPath)
    {
        string path = ArchiveImagePath.Resolve(archive, imageId, "TIF");
        string before = await HashFileAsync(path);
        var observer = new Observer();
        await using var renderer = new ProcessPageRenderer(Path.GetFullPath(executable), observer);
        var asset = new DocumentImage(imageId, 119, "TIF", 200, [Path.GetFullPath(archive)], 0);
        var timings = new List<object>(); var traverse = new List<long>(); var hashes = new Dictionary<int, string>();
        using var traversalHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long peakWorkingSet = 0, peakPrivate = 0;
        void SampleMemory()
        {
            using var child = Process.GetProcessById(observer.ProcessId); child.Refresh();
            peakWorkingSet = Math.Max(peakWorkingSet, child.PeakWorkingSet64); peakPrivate = Math.Max(peakPrivate, child.PrivateMemorySize64);
        }
        async Task<PageFrame> Read(int page, int edge = 1600, int turns = 0)
        {
            var watch = Stopwatch.StartNew(); var frame = await renderer.RenderAsync(asset, page, edge, edge, turns, default);
            long elapsed = watch.ElapsedMilliseconds; SampleMemory();
            if (frame.PageCount != 200 || frame.Pixels.Length != frame.Width * frame.Height * 4) throw new InvalidDataException("Unexpected stress rendition.");
            string hash = Convert.ToHexString(SHA256.HashData(frame.Pixels));
            if (edge == 1600 && turns == 0)
            {
                if (hashes.TryGetValue(page, out var previous) && previous != hash) throw new InvalidDataException("Inconsistent rendition.");
                hashes[page] = hash;
            }
            timings.Add(new { Page = page + 1, Edge = edge, Rotation = turns * 90, TotalMs = elapsed, CodecMs = frame.DecodeMilliseconds,
                frame.Width, frame.Height, PixelSha256 = hash });
            return frame;
        }
        foreach (int page in new[] { 0, 199, 99, 0, 199 }) await Read(page);
        if (hashes[0] == hashes[199]) throw new InvalidDataException("First/last pages unexpectedly match.");
        await Read(199, 3200, 1);
        // The event observes a flushed request; cancellation is real IPC cancellation, not a timed guess about codec speed.
        using var cancel = new CancellationTokenSource(); observer.RequestSent = () => cancel.Cancel();
        int cancelledPid = observer.ProcessId; using var cancelledChild = Process.GetProcessById(cancelledPid);
        var cancellationWatch = Stopwatch.StartNew(); bool cancelled = false;
        try { await renderer.RenderAsync(asset, 199, 3200, 3200, 0, cancel.Token); }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested) { cancelled = true; }
        finally { observer.RequestSent = null; }
        long cancellationMs = cancellationWatch.ElapsedMilliseconds;
        if (!cancelled || !cancelledChild.HasExited) throw new InvalidOperationException("Cancellation did not terminate the active worker.");
        await Read(199); int restartedPid = observer.ProcessId;
        if (restartedPid == cancelledPid) throw new InvalidOperationException("Expected a fresh worker after cancellation.");
        for (int page = 0; page < 200; page++)
        {
            var watch = Stopwatch.StartNew(); var frame = await renderer.RenderAsync(asset, page, 1600, 1600, 0, default);
            traverse.Add(watch.ElapsedMilliseconds); SampleMemory();
            if (frame.PageCount != 200) throw new InvalidDataException("Page count changed.");
            traversalHash.AppendData(frame.Pixels);
            if (page % 20 == 19) Console.Error.WriteLine($"Rendered {page + 1}/200 pages");
        }
        // Revisit scaling after tiered JIT warm-up so the native-size optimization does not hide a zoom regression.
        for (int i = 0; i < 5; i++) await Read(199, 3200, 1);
        using var lastChild = Process.GetProcessById(observer.ProcessId); await renderer.DisposeAsync();
        if (!lastChild.HasExited) throw new InvalidOperationException("Worker survived disposal.");
        if (before != await HashFileAsync(path)) throw new InvalidDataException("Source file changed.");
        var ordered = traverse.Order().ToArray();
        var report = new { SourceBytes = new FileInfo(path).Length, Pages = 200, SourceSha256 = before,
            Runtime = Environment.Version.ToString(), Cache = "Warm OS cache; no system cache flush", Timings = timings,
            AllPages = new { Count = traverse.Count, TotalMs = traverse.Sum(), MedianMs = ordered[100], P95Ms = ordered[189], MaxMs = ordered[^1] },
            TraversalPixelSha256 = Convert.ToHexString(traversalHash.GetHashAndReset()),
            PeakWorkerWorkingSetBytes = peakWorkingSet, MaxSampledWorkerPrivateBytes = peakPrivate,
            CancellationMs = cancellationMs, CancelledAfterIpcFlush = cancelled, RestartVerified = true, ShutdownVerified = true, SourceUnchanged = true };
        string fullReport = Path.GetFullPath(reportPath); Directory.CreateDirectory(Path.GetDirectoryName(fullReport)!);
        await File.WriteAllTextAsync(fullReport, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine(JsonSerializer.Serialize(report));
    }

    private static async Task<string> HashFileAsync(string path)
    {
        await using var stream = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(stream));
    }
    private sealed class Observer : ILogger<ProcessPageRenderer>
    {
        internal int ProcessId; internal Action? RequestSent;
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
                foreach (var field in fields) if (field.Key == "ProcessId") ProcessId = Convert.ToInt32(field.Value);
            if (eventId.Id == 2101) RequestSent?.Invoke();
        }
    }
}
