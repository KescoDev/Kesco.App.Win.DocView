namespace DocView.Imaging.Contracts;

/// <summary>Compiled codec identity obtained from the actual selected implementation, never an environment label.</summary>
public sealed record TiffBackendIdentity(string Backend, string LibraryVersion, int? NativeAbi, bool BigTiff,
    string[] AvailableCodecs);

/// <summary>Monotonic stage timing; aggregate call time is distinct from inclusive wall-clock spans.</summary>
public sealed record TiffStageMeasurement(string Stage, long StartTick, long DurationTicks, int Calls, string Aggregation);

/// <summary>Optional v1 diagnostics in existing length-prefixed JSON headers; no document bytes or paths.</summary>
public sealed record TiffRequestDiagnostics(int Version, string OperationId, long Frequency,
    TiffBackendIdentity Identity, TiffStageMeasurement[] Stages, string[] Missing, bool NestedDurationsAdditive = false)
{
    /// <summary>Opt-in bounded direct selected-TIFF API intervals; null means capture was not enabled.</summary>
    public TiffLibraryCapture? LibraryCalls { get; init; }
    /// <summary>Actual bounded structure captured from the request-owned read handle.</summary>
    public TiffStructureDiagnostic? Structure { get; init; }
    /// <summary>Explicitly enabled perimeter aggregates; never contains source pixels or paths.</summary>
    public TiffEdgeCapture? Edges { get; init; }
}

/// <summary>One actual API/shim call wall interval, including library-owned IO callbacks; never exclusive CPU.</summary>
public sealed record TiffLibraryInterval(string Library, long StartTick, long DurationTicks, string Outcome);

/// <summary>Complete describes only this selected-TIFF boundary, not PDF/Core or a whole GUI action.</summary>
public sealed record TiffLibraryCapture(string Clock, TiffLibraryInterval[] Intervals, int Calls, int DroppedEvents,
    bool Complete, string Scope);
