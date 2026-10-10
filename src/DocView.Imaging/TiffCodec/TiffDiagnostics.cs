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
    private TiffDiagnostics() { previous = current; current = this; }
    /// <summary>Begins one synchronous worker request; scopes restore their previous thread context.</summary>
    public static TiffDiagnostics BeginRequest() => new();
    /// <summary>Returns the identity of the implementation compiled into this worker.</summary>
    public static TiffBackendIdentity Identity() => TiffCodec.Tiff.Identity();
    internal static IDisposable Measure(string stage, bool inclusive = false) => new Timing(current, stage, inclusive);
    /// <summary>Snapshots bounded stage aggregates. Nested inclusive intervals must never be summed.</summary>
    public TiffRequestDiagnostics Snapshot()
    {
        var measured = stages.Select(pair => new TiffStageMeasurement(pair.Key, pair.Value.First, pair.Value.Ticks,
            pair.Value.Calls, pair.Value.Inclusive ? "InclusiveIntervals" : "SumNonoverlappingCalls")).ToList();
        measured.Add(new("WorkerTotal", start, Stopwatch.GetTimestamp() - start, 1, "InclusiveIntervals"));
        string[] required = ["MetadataDirectory", "ReadDecodeCombined", "TransformResampleWithDecode", "AnnotationComposition", "Encode"];
        return new(1, operationId, Stopwatch.Frequency, Identity(), measured.ToArray(), required.Where(name => !stages.ContainsKey(name)).ToArray());
    }
    /// <summary>Restores the previous measurement context.</summary>
    public void Dispose() => current = previous;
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
