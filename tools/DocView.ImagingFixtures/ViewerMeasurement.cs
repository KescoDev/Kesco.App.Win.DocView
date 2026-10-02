using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.ImagingFixtures;

/// <summary>Development measurement of real native decoding through guarded sessions and the production lazy thumbnail cache.</summary>
/// <remarks>No WPF, SQL or production access is simulated as verified here. Explicit metadata refers only to the supplied
/// synthetic archive. Two distinct read origins create independent workers under the shared decoder budget. Reports stay
/// outside Git. Forced collections at sampling boundaries measure retained managed bytes, never change application GC policy.</remarks>
public static class ViewerMeasurement
{
    /// <summary>Measures native-cold thumbnail/page, bounded repeated viewport traversal, cancellation, ownership and source integrity.</summary>
    public static async Task RunAsync(string executable, string archive, int imageId, string reportPath)
    {
        string path = ArchiveImagePath.Resolve(archive, imageId, "TIF");
        string sourceHash = await HashAsync(path);
        var reader = new CorpusReader(archive, imageId, new FileInfo(path).Length);
        var probes = new List<WorkerProbe>();
        var ownedWorkers = new List<Process>();
        await using var registry = new DocumentSessionRegistry(reader, reader, () =>
        {
            var probe = new WorkerProbe(); probes.Add(probe);
            return new ProcessPageRenderer(Path.GetFullPath(executable), probe);
        }, NullLogger<DocumentContentCatalog>.Instance);
        var thumbnailOrigin = new WorkDocumentContext(new(1));
        var pageOrigin = new DocumentNodeContext(119);
        await using var thumbnailLease = await registry.AcquireAsync(new(thumbnailOrigin, 119), default);
        await using var pageLease = await registry.AcquireAsync(new(pageOrigin, 119), default);
        await using var thumbnails = new ViewportThumbnailViewModel(thumbnailLease.Content);
        var samples = new List<object>();
        var pageTimes = new List<long>();
        var thumbnailTimes = new List<long>();
        var watch = Stopwatch.StartNew();
        await thumbnails.SetViewportAsync(thumbnailOrigin, reader.Image, [0]);
        long coldThumbnailMs = watch.ElapsedMilliseconds;
        if (thumbnails.Visible[0].Frame is null) throw new InvalidDataException(thumbnails.Error);
        watch.Restart();
        await pageLease.Content.RenderAsync(pageOrigin, reader.Image, 0, 1600, 1600, 0, pageLease.Lifetime);
        long coldPageMs = watch.ElapsedMilliseconds;
        foreach (var probe in probes) ownedWorkers.Add(Process.GetProcessById(probe.ProcessId));
        long maxCacheBytes = thumbnails.CachedBytes;
        int maxParentHandles = 0, maxWorkerHandles = 0;
        long maxParentPrivate = 0, maxWorkerPrivate = 0;
        using var parent = Process.GetCurrentProcess();
        void Sample(int cycle, int page)
        {
            long managed = GC.GetTotalMemory(forceFullCollection: true);
            parent.Refresh(); maxParentHandles = Math.Max(maxParentHandles, parent.HandleCount);
            maxParentPrivate = Math.Max(maxParentPrivate, parent.PrivateMemorySize64);
            var workers = ownedWorkers.Select(worker =>
            {
                worker.Refresh(); maxWorkerHandles = Math.Max(maxWorkerHandles, worker.HandleCount);
                maxWorkerPrivate = Math.Max(maxWorkerPrivate, worker.PrivateMemorySize64);
                return new { worker.Id, PrivateBytes = worker.PrivateMemorySize64, WorkingSetBytes = worker.WorkingSet64, Handles = worker.HandleCount };
            }).ToArray();
            samples.Add(new
            {
                Cycle = cycle,
                Page = page + 1,
                ManagedRetainedBytes = managed,
                ParentPrivateBytes = parent.PrivateMemorySize64,
                ParentWorkingSetBytes = parent.WorkingSet64,
                ParentHandles = parent.HandleCount,
                CacheBytes = thumbnails.CachedBytes,
                Visible = thumbnails.Visible.Count,
                Workers = workers
            });
        }
        try
        {
            Sample(0, 0);
            for (int cycle = 1; cycle <= 3; cycle++)
            {
                for (int first = 0; first < 200; first += 4)
                {
                    if (cycle == 1)
                        for (int page = first; page < first + 4; page++)
                        {
                            watch.Restart();
                            var frame = await pageLease.Content.RenderAsync(pageOrigin, reader.Image, page, 1600, 1600, 0, pageLease.Lifetime);
                            pageTimes.Add(watch.ElapsedMilliseconds);
                            if (frame.PageCount != 200) throw new InvalidDataException("Stress page count changed.");
                        }
                    watch.Restart();
                    await thumbnails.SetViewportAsync(thumbnailOrigin, reader.Image, Enumerable.Range(first, 4).ToArray(),
                        prefetch: Enumerable.Range(first + 4, Math.Min(2, 200 - first - 4)).ToArray());
                    thumbnailTimes.Add(watch.ElapsedMilliseconds);
                    if (thumbnails.Visible.Count != 4 || thumbnails.Visible.Any(row => row.Frame is null))
                        throw new InvalidDataException("Incomplete lazy viewport: " + thumbnails.Error);
                    maxCacheBytes = Math.Max(maxCacheBytes, thumbnails.CachedBytes);
                    if (maxCacheBytes > 16L * 1024 * 1024) throw new InvalidDataException("Thumbnail cache exceeded its byte budget.");
                    if (first % 40 == 36) Sample(cycle, first + 3);
                }
                Console.Error.WriteLine($"Viewer viewport cycle {cycle}/3 completed");
            }
            using var cancel = new CancellationTokenSource();
            probes[1].RequestSent = () => cancel.Cancel();
            watch.Restart(); bool cancelled = false;
            try { await pageLease.Content.RenderAsync(pageOrigin, reader.Image, 199, 3200, 3200, 0, cancel.Token); }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { cancelled = true; }
            finally { probes[1].RequestSent = null; }
            long cancellationMs = watch.ElapsedMilliseconds;
            if (!cancelled || !ownedWorkers[1].HasExited) throw new InvalidOperationException("Active decoder survived IPC cancellation.");
            await pageLease.Content.RenderAsync(pageOrigin, reader.Image, 199, 1600, 1600, 0, pageLease.Lifetime);
            using var restarted = Process.GetProcessById(probes[1].ProcessId);
            if (restarted.Id == ownedWorkers[1].Id) throw new InvalidOperationException("Cancelled worker was reused.");
            await thumbnails.DisposeAsync();
            if (thumbnails.CachedBytes != 0 || thumbnails.Visible.Count != 0) throw new InvalidOperationException("Closed viewport retained its cache.");
            await thumbnailLease.DisposeAsync(); await pageLease.DisposeAsync(); await registry.DisposeAsync();
            if (ownedWorkers.Any(worker => !worker.HasExited) || !restarted.HasExited) throw new InvalidOperationException("Worker survived last lease.");
            if (sourceHash != await HashAsync(path)) throw new InvalidDataException("Source TIFF changed.");
            var ordered = pageTimes.Order().ToArray();
            var thumbnailOrdered = thumbnailTimes.Order().ToArray();
            var report = new
            {
                SourceBytes = reader.Image.Bytes,
                Pages = 200,
                SourceSha256 = sourceHash,
                Runtime = Environment.Version.ToString(),
                Cache = "Warm OS disk cache; native-cold means fresh decoder process",
                ColdThumbnailMs = coldThumbnailMs,
                ColdPageMs = coldPageMs,
                AllPages = new { Count = pageTimes.Count, TotalMs = pageTimes.Sum(), MedianMs = ordered[100], P95Ms = ordered[189] },
                ThumbnailViewports = new
                {
                    Count = thumbnailTimes.Count,
                    PagesPerViewport = 4,
                    Cycles = 3,
                    MedianMs = thumbnailOrdered[thumbnailOrdered.Length / 2],
                    P95Ms = thumbnailOrdered[(thumbnailOrdered.Length * 95 / 100) - 1]
                },
                MaximumCacheBytes = maxCacheBytes,
                MaximumParentPrivateBytes = maxParentPrivate,
                MaximumWorkerPrivateBytes = maxWorkerPrivate,
                MaximumParentHandles = maxParentHandles,
                MaximumWorkerHandles = maxWorkerHandles,
                MemorySamples = samples,
                CancellationMs = cancellationMs,
                CancelledAfterIpcFlush = true,
                RestartVerified = true,
                ShutdownVerified = true,
                CacheCleared = true,
                SourceUnchanged = true
            };
            string output = Path.GetFullPath(reportPath); Directory.CreateDirectory(Path.GetDirectoryName(output)!);
            await File.WriteAllTextAsync(output, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
            Console.WriteLine($"Viewer report saved: {output}");
        }
        finally { foreach (var process in ownedWorkers) process.Dispose(); }
    }

    private static async Task<string> HashAsync(string path)
    { await using var stream = File.OpenRead(path); return Convert.ToHexString(await SHA256.HashDataAsync(stream)); }

    /// <summary>Explicit synthetic metadata; never queries or authorizes a real database document.</summary>
    private sealed class CorpusReader(string archive, int imageId, long bytes) : IDocumentContentReader, IArchiveLocationProvider
    {
        internal DocumentImageMetadata Image { get; } = new(imageId, 119, new(2026, 10, 1), 1, new(2026, 10, 1), 1,
            1, new(2026, 10, 1), 1, "TIF", 200, bytes, null, "");
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentContentSnapshot?>(new(119, imageId, false, [Image])); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int documentId, int id, int page, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<DocumentImagePage?>(new(Image, 0)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int documentId, int id, CancellationToken token)
        { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "Synthetic corpus", Path.GetFullPath(archive), true)]); }
    }

    private sealed class WorkerProbe : ILogger<ProcessPageRenderer>
    {
        internal int ProcessId;
        internal Action? RequestSent;
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error, Func<TState, Exception?, string> format)
        {
            if (state is IEnumerable<KeyValuePair<string, object?>> fields)
                foreach (var field in fields) if (field.Key == "ProcessId") ProcessId = Convert.ToInt32(field.Value);
            if (eventId.Id == 2101) RequestSent?.Invoke();
        }
    }
}
