using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.EditorPerf.Measurement;

/// <summary>Numeric allowlisted diagnostics; never formats a dependency message, scope, path or exception.</summary>
internal sealed class ProbeLogger<T>(Journal journal) : ILogger<T>
{
    internal Action? Flushed;
    internal int ProcessId;
    public bool IsEnabled(LogLevel level) => true;
    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
    public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> formatter)
    {
        if (state is not IEnumerable<KeyValuePair<string, object?>> fields) return;
        var values = fields.ToDictionary(pair => pair.Key, pair => pair.Value);
        if (values.TryGetValue("ProcessId", out var pid)) ProcessId = Convert.ToInt32(pid);
        if (id.Id == 2101) Flushed?.Invoke();
        if (id.Id == 2203)
            journal.Events.Enqueue(new(Stopwatch.GetTimestamp(), Convert.ToString(values.GetValueOrDefault("Mode")) ?? "Unknown",
                values.GetValueOrDefault("MetricsAvailable") is true,
                Convert.ToInt64(values.GetValueOrDefault("PeakWorkingSetBytes") ?? 0),
                Convert.ToInt64(values.GetValueOrDefault("PeakCommittedBytes") ?? 0),
                Convert.ToDouble(values.GetValueOrDefault("CpuMs") ?? 0)));
    }
}

/// <summary>Writes each completed operation immediately; managed allocation includes all parent threads during that operation.</summary>
internal sealed class Journal : IDisposable
{
    private readonly StreamWriter writer;
    internal readonly ConcurrentQueue<NativeEvent> Events = new();
    internal sealed record NativeEvent(long Tick, string Mode, bool Available, long PeakWorkingSetBytes, long PeakCommittedBytes, double CpuMs);
    internal Journal(string root, string mode) => writer = new(Path.Combine(root, mode + "-operations.jsonl"), false) { AutoFlush = true };
    internal async Task<PageFrame?> MeasureAsync(string corpus, string scenario, int iteration, Func<Task<PageFrame?>> work, bool negative = false)
    {
        long tick = Stopwatch.GetTimestamp(), allocated = GC.GetTotalAllocatedBytes(false);
        int[] gc = [GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2)];
        using var parent = Process.GetCurrentProcess(); double cpu = parent.TotalProcessorTime.TotalMilliseconds;
        int events = Events.Count; PageFrame? frame = null; string outcome = "PASS", failure = "";
        try { frame = await work(); if (negative) { outcome = "FAIL"; failure = "UnexpectedNegativeSuccess"; } }
        catch (Exception error) when (error is not OutOfMemoryException)
        { outcome = negative ? "EXPECTED_REFUSAL" : "FAIL"; failure = error.GetType().Name; }
        long end = Stopwatch.GetTimestamp(); parent.Refresh();
        var info = GC.GetGCMemoryInfo();
        var workers = Events.Skip(events).ToArray();
        var record = new
        {
            Corpus = corpus, Scenario = scenario, Iteration = iteration, Outcome = outcome, FailureType = failure,
            StartTick = tick, EndTick = end, WallMs = Stopwatch.GetElapsedTime(tick, end).TotalMilliseconds,
            ParentCpuMs = parent.TotalProcessorTime.TotalMilliseconds - cpu,
            ParentAllocatedBytes = GC.GetTotalAllocatedBytes(false) - allocated, ParentRetainedBytes = GC.GetTotalMemory(false),
            Gc0 = GC.CollectionCount(0) - gc[0], Gc1 = GC.CollectionCount(1) - gc[1], Gc2 = GC.CollectionCount(2) - gc[2],
            LastGcHeapBytes = info.HeapSizeBytes, LastGcLohBytes = info.GenerationInfo.Length > 3 ? info.GenerationInfo[3].SizeAfterBytes : 0,
            WorkerExitCount = workers.Length, WorkerCpuMs = workers.Where(w => w.Available).Sum(w => w.CpuMs),
            WorkerMetricsAvailableCount = workers.Count(w => w.Available),
            WorkerStages = workers,
            MaxSingleExitedWorkerPeakCommitBytes = workers.Length == 0 ? 0 : workers.Max(w => w.PeakCommittedBytes),
            DecodeMs = frame?.DecodeMilliseconds, Width = frame?.Width, Height = frame?.Height, PixelBytes = frame?.Pixels.Length,
            PixelSha256 = frame is null ? null : Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(frame.Pixels))
        };
        writer.WriteLine(JsonSerializer.Serialize(record)); return frame;
    }
    internal void Evidence(object record) => writer.WriteLine(JsonSerializer.Serialize(record));
    public void Dispose() => writer.Dispose();
}
