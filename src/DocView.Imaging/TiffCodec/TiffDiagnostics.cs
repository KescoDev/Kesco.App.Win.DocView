using System.Diagnostics;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Worker-local monotonic measurements shared symmetrically by the two selected codec adapters.</summary>
public sealed class TiffDiagnostics : IDisposable
{
    [ThreadStatic] private static TiffDiagnostics? current;
    private readonly TiffDiagnostics? previous;
    private readonly Dictionary<string, (long First, long Ticks, int Calls, bool Inclusive)> stages = [];
    private readonly string operationId = Guid.NewGuid().ToString("N");
    private readonly long start = Stopwatch.GetTimestamp();
    private readonly List<TiffLibraryInterval>? libraryCalls;
    private int directCalls, droppedCalls;
    private int libraryDepth;
    private long libraryFirstStart, libraryRootStart, libraryUnionTicks;
    private TiffDiagnostics(bool captureLibraryCalls)
    { previous = current; current = this; libraryCalls = captureLibraryCalls ? [] : null; }
    /// <summary>Begins one synchronous worker request; scopes restore their previous thread context.</summary>
    public static TiffDiagnostics BeginRequest(bool? captureLibraryCalls = null) =>
        new(captureLibraryCalls ?? Environment.GetEnvironmentVariable("DOCVIEW_CODEC_INTERVALS") == "1");
    /// <summary>Returns the identity of the implementation compiled into this worker.</summary>
    public static TiffBackendIdentity Identity() => TiffCodec.Tiff.Identity();
    internal static IDisposable Measure(string stage, bool inclusive = false) => new Timing(current, stage, inclusive);
    internal static LibraryTiming? MeasureLibrary(string library) => current?.libraryCalls is not null ? new(current, library) : null;
    /// <summary>Snapshots bounded stage aggregates. Nested inclusive intervals must never be summed.</summary>
    public TiffRequestDiagnostics Snapshot()
    {
        var identity = Identity();
        var measured = stages.Select(pair => new TiffStageMeasurement(pair.Key, pair.Value.First, pair.Value.Ticks,
            pair.Value.Calls, pair.Value.Inclusive ? "InclusiveIntervals" : "SumNonoverlappingCalls")).ToList();
        if (directCalls > 0 && libraryDepth == 0)
            measured.Add(new("SelectedLibraryApiUnion", libraryFirstStart, libraryUnionTicks, directCalls,
                "UnionSelectedApiIncludingIoCallbacksUntilSnapshot"));
        measured.Add(new("WorkerTotal", start, Stopwatch.GetTimestamp() - start, 1, "InclusiveIntervals"));
        string[] required = ["MetadataDirectory", "ReadDecodeCombined", "TransformResampleWithDecode", "AnnotationComposition", "Encode"];
        var missing = required.Where(name => !stages.ContainsKey(name)).ToList();
        if (libraryDepth != 0) missing.Add("SelectedLibraryApiUnionActiveCall");
        return new(1, operationId, Stopwatch.Frequency, identity, measured.ToArray(), missing.ToArray())
        {
            LibraryCalls = libraryCalls is null ? null : new("Stopwatch", libraryCalls.ToArray(), directCalls, droppedCalls,
                droppedCalls == 0, "SelectedTiffApiUntilSnapshotIncludingIoCallbacks.NotWholeAction")
        };
    }
    /// <summary>Restores the previous measurement context.</summary>
    public void Dispose() => current = previous;
    internal sealed class LibraryTiming(TiffDiagnostics owner, string library) : IDisposable
    {
        private readonly long start = owner.EnterLibrary();
        private bool failed;
        internal void Failed() => failed = true;
        public void Dispose()
        {
            long end = Stopwatch.GetTimestamp();
            long duration = end - start;
            owner.ExitLibrary(end);
            owner.directCalls++;
            if (owner.libraryCalls!.Count < 32) owner.libraryCalls.Add(new(library, start, duration, failed ? "Threw" : "Returned"));
            else owner.droppedCalls++;
        }
    }
    private long EnterLibrary()
    {
        long tick = Stopwatch.GetTimestamp();
        if (libraryDepth++ == 0)
        {
            libraryRootStart = tick;
            if (directCalls == 0) libraryFirstStart = tick;
        }
        return tick;
    }
    private void ExitLibrary(long tick)
    {
        if (--libraryDepth == 0) libraryUnionTicks = checked(libraryUnionTicks + tick - libraryRootStart);
    }
    private sealed class Timing(TiffDiagnostics? owner, string stage, bool inclusive) : IDisposable
    {
        private readonly long start = Stopwatch.GetTimestamp();
        public void Dispose()
        {
            if (owner is null) return;
            long duration = Stopwatch.GetTimestamp() - start;
            var old = owner.stages.GetValueOrDefault(stage);
            owner.stages[stage] = (old.Calls == 0 ? start : old.First, checked(old.Ticks + duration), old.Calls + 1, inclusive || old.Inclusive);
        }
    }
}
