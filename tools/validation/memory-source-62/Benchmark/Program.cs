using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Security.Cryptography;
using DocView.Application;
using DocView.Imaging.Contracts;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

if (args.Length != 5) throw new ArgumentException("worker archive-root format page-count output-json");
string worker = Path.GetFullPath(args[0]), root = Path.GetFullPath(args[1]), format = args[2];
int pages = int.Parse(args[3]); string path = ArchiveImagePath.Resolve(root, 1, format);
long length = new FileInfo(path).Length;
var rows = new List<object>();
object? budget = typeof(ProcessPageRenderer).Assembly.GetType("DocView.Infrastructure.SourceSnapshotBudget")?
    .GetProperty("Shared", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
long? Counter(string name) => budget?.GetType().GetProperty(name)?.GetValue(budget) as long?;
for (int repetition = 0; repetition < 5; repetition++)
{
    var logger = new Workers(); var renderer = new ProcessPageRenderer(worker, logger);
    long? beforeOpens = Counter("SourceOpenCount"), beforeRead = Counter("SourceReadBytes");
    var image = new DocumentImage(1, 1, format, pages, [root], 0, length);
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    using var sampling = new CancellationTokenSource();
    long parentPrivate = 0, workerPrivate = 0;
    var monitor = Task.Run(async () =>
    {
        using var current = Process.GetCurrentProcess();
        while (!sampling.IsCancellationRequested)
        {
            current.Refresh(); parentPrivate = Math.Max(parentPrivate, current.PrivateMemorySize64);
            long combined = 0;
            var readers = budget?.GetType().GetProperty("ActiveReaderProcessIds")?.GetValue(budget) as IEnumerable<int> ?? [];
            foreach (int pid in logger.Ids.Keys.Concat(readers).Distinct().ToArray())
                try { using var process = Process.GetProcessById(pid); combined += process.PrivateMemorySize64; } catch (ArgumentException) { } catch (InvalidOperationException) { }
            workerPrivate = Math.Max(workerPrivate, combined);
            try { await Task.Delay(10, sampling.Token); } catch (OperationCanceledException) { }
        }
    });
    var operations = new List<object>();
    async Task Measure(string operation, Func<Task<PageFrame>> run)
    {
        long allocated = GC.GetTotalAllocatedBytes(true); var watch = Stopwatch.StartNew();
        PageFrame frame = await run().WaitAsync(deadline.Token);
        double elapsed = watch.Elapsed.TotalMilliseconds; long allocation = GC.GetTotalAllocatedBytes(true) - allocated;
        string pixels = Convert.ToHexString(SHA256.HashData(frame.Pixels)); // Control hash stays outside measured render time/allocation.
        operations.Add(new { Operation = operation, Milliseconds = elapsed,
            AllocatedBytes = allocation, PixelDigest = pixels, frame.Width, frame.Height, frame.PdfDiagnostics,
            OpensAfter = Counter("SourceOpenCount"), ReadBytesAfter = Counter("SourceReadBytes") });
    }
    try
    {
        await Measure("initial", () => renderer.RenderAsync(image, 0, 1600, 1600, 0, deadline.Token));
        foreach (int page in Enumerable.Range(1, Math.Min(4, pages - 1)))
            await Measure("sequential", () => renderer.RenderAsync(image, page, 1600, 1600, 0, deadline.Token));
        foreach (int page in new[] { pages - 1, pages / 2, Math.Min(7, pages - 1) })
            await Measure("random", () => renderer.RenderAsync(image, page, 1600, 1600, 0, deadline.Token));
        await Measure("return", () => renderer.RenderAsync(image, 0, 1600, 1600, 0, deadline.Token));
        for (int turns = 0; turns < 4; turns++)
        { int rotation = turns; await Measure("rotation", () => renderer.RenderAsync(image, 1, 1600, 1600, rotation, deadline.Token)); }
        foreach (int page in Enumerable.Range(0, Math.Min(8, pages)))
            await Measure("thumbnail", () => renderer.RenderThumbnailAsync(image, page, 110, 110, 0, deadline.Token));
        await Measure("resize", () => renderer.RenderAsync(image, 0, 900, 900, 0, deadline.Token));
        await Measure("roi", () => renderer.RenderRegionAsync(image, 0, 900, 900, 0, new(10, 10, 20, 20), deadline.Token));
        await Measure("second-consumer", () => renderer.RenderAsync(image with { StoredQuarterTurns = 0 }, 1, 1600, 1600, 0, deadline.Token));
    }
    finally
    {
        var close = Stopwatch.StartNew(); await renderer.DisposeAsync(); double closeMs = close.Elapsed.TotalMilliseconds;
        sampling.Cancel(); await monitor;
        rows.Add(new { Repetition = repetition, Operations = operations, CloseMilliseconds = closeMs,
            SourceOpens = Counter("SourceOpenCount") - beforeOpens, SourceReadBytes = Counter("SourceReadBytes") - beforeRead,
            PeakSourceBytes = Counter("PeakBytes"), SourceBytesAfterClose = Counter("ReservedBytes"),
            PeakParentPrivateBytes = parentPrivate, PeakDecoderPrivateBytes = workerPrivate });
    }
}
File.WriteAllText(args[4], JsonSerializer.Serialize(new { Format = format, Pages = pages, Bytes = length, Repetitions = rows,
    OperatingSystemCache = "Uncontrolled; no cold-cache claim", FullPageCache = false,
    SecondConsumer = "Renderer sharing only; actual two-window UI has separate proof",
    MemorySampling = "10ms private/committed samples; owned decoder and source-admission workers included" }, new JsonSerializerOptions { WriteIndented = true }));

sealed class Workers : ILogger<ProcessPageRenderer>
{
    internal readonly System.Collections.Concurrent.ConcurrentDictionary<int, byte> Ids = new();
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public bool IsEnabled(LogLevel level) => true;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (state is IEnumerable<KeyValuePair<string, object?>> values)
            foreach (var pair in values) if (pair.Key == "ProcessId" && pair.Value is int pid) Ids[pid] = 0;
    }
}
