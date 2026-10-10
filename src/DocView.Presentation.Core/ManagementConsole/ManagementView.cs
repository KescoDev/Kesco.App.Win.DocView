using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Shared bounded semantics for live and saved events. Pause changes only the observer.</summary>
public sealed class ManagementView
{
    private readonly Queue<ManagementEvent> history = new();
    private ManagementEvent[]? frozen;
    /// <summary>Human display preset, independent of file admission.</summary>
    public ManagementPreset Preset { get; set; } = ManagementPreset.Normal;
    /// <summary>Bounded plain-text filter; never interpreted as regex.</summary>
    public string Search { get; set; } = "";
    /// <summary>Optional component filter.</summary>
    public string Component { get; set; } = "";
    /// <summary>Optional database key.</summary>
    public string DatabaseKey { get; set; } = "";
    /// <summary>Only failed SQL/operation rows.</summary>
    public bool ErrorsOnly { get; set; }
    /// <summary>Only executing commands/operations.</summary>
    public bool ActiveOnly { get; set; }
    /// <summary>Client duration threshold in milliseconds.</summary>
    public double? MinimumDuration { get; set; }
    /// <summary>Optional operation correlation filter.</summary>
    public Guid? OperationId { get; set; }
    /// <summary>Inclusive observer timestamp boundary.</summary>
    public DateTimeOffset? Since { get; set; }
    /// <summary>Optional minimum display level, independent of the file.</summary>
    public string MinimumLevel { get; set; } = "Verbose";
    /// <summary>Observed event count before display filtering.</summary>
    public int Count => history.Count;
    /// <summary>Retired in-memory rows, never claimed as file loss.</summary>
    public long Retired { get; private set; }
    /// <summary>Whether a detached display snapshot is frozen.</summary>
    public bool Paused => frozen is not null;
    /// <summary>Appends detached records; exact sequence is retained for repeated SQL executions.</summary>
    public void Add(IEnumerable<ManagementEvent> events)
    {
        foreach (var item in events) { history.Enqueue(item); while (history.Count > 4096) { history.Dequeue(); Retired++; } }
    }
    /// <summary>Freeze/unfreeze the display without affecting producers.</summary>
    public void TogglePause() => frozen = frozen is null ? history.ToArray() : null;
    /// <summary>Reset observer filters, never the source or file.</summary>
    public void ResetFilters() { Search = Component = DatabaseKey = ""; ErrorsOnly = ActiveOnly = false; MinimumDuration = null; OperationId = null; Since = null; MinimumLevel = "Verbose"; }
    /// <summary>Related records from this observer's bounded history, without rerunning an operation.</summary>
    public ManagementEvent[] Related(Guid? operationId) => operationId is null ? []
        : (frozen ?? history.ToArray()).Where(x => x.OperationId == operationId).TakeLast(32).ToArray();
    /// <summary>Meaningful rows; SQL start/end share one CommandId and retain distinct parallel executions.</summary>
    public ManagementEvent[] Rows()
    {
        IEnumerable<ManagementEvent> rows = frozen ?? history.ToArray();
        if (Preset == ManagementPreset.SqlOnly)
            rows = rows.Where(IsSql).GroupBy(x => Field(x, "CommandId")).Select(x => x.Last());
        else rows = rows.Where(x => Preset switch
        {
            ManagementPreset.Brief => IsError(x) || x.Level == "Warning" || Field(x, "Outcome") is "Success" or "Cancelled" or "Error",
            ManagementPreset.Normal => IsError(x) || x.Level is "Warning" or "Information",
            ManagementPreset.Detailed => x.Level != "Verbose",
            _ => true
        });
        rows = rows.Where(x => (!ErrorsOnly || IsError(x) || Field(x, "Outcome") is "Error" or "Timeout")
            && (!ActiveOnly || Field(x, "Outcome") == "Active")
            && (DatabaseKey.Length == 0 || Field(x, "DatabaseKey") == DatabaseKey)
            && (Component.Length == 0 || x.Component.Contains(Component, StringComparison.OrdinalIgnoreCase))
            && (OperationId is null || x.OperationId == OperationId)
            && (Since is null || x.Timestamp >= Since)
            && Level(x.Level) >= Level(MinimumLevel)
            && (Search.Length == 0 || (x.Message + " " + x.Operation + " " + string.Join(" ", x.Properties.Values)).Contains(Search[..Math.Min(256, Search.Length)], StringComparison.OrdinalIgnoreCase))
            && (MinimumDuration is null || double.TryParse(Field(x, "ElapsedMs"), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double ms) && ms >= MinimumDuration));
        if (Preset == ManagementPreset.Brief)
            rows = rows.GroupBy(x => (x.Component, x.EventId, x.Level, x.Operation,
                Summary: Field(x, "DiagnosticFingerprint") is { Length: > 0 } fingerprint ? fingerprint : x.Message)).Select(group =>
            {
                var latest = group.Last(); var fields = new Dictionary<string, string>(latest.Properties)
                    { ["RepeatCount"] = group.Count().ToString(System.Globalization.CultureInfo.InvariantCulture) };
                return latest with { Properties = fields };
            }).OrderBy(x => x.Sequence);
        return rows.ToArray();
    }
    /// <summary>Source metadata determines SQL membership, never localized text parsing.</summary>
    public static bool IsSql(ManagementEvent item) => item.EventId == 3101 && Field(item, "CommandId").Length > 0;
    /// <summary>Safe primitive property accessor.</summary>
    public static string Field(ManagementEvent item, string key) => item.Properties.TryGetValue(key, out var value) ? value : "";
    private static bool IsError(ManagementEvent item) => item.Level is "Error" or "Fatal" or "Critical";
    private static int Level(string level) => level switch { "Verbose" or "Trace" => 0, "Debug" => 1, "Information" => 2, "Warning" => 3, "Error" => 4, "Fatal" or "Critical" => 5, _ => 0 };
}

/// <summary>Bounded completed-operation statistics from measured durations, without summing parallel spans.</summary>
public sealed class OperationStatistics(TimeProvider? time = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly Queue<(OperationObservation Value, long Stamp)> window = new();
    /// <summary>Monotonic observation interval; independent of wall-clock adjustments.</summary>
    public TimeSpan Interval { get; set; } = TimeSpan.FromMinutes(15);
    /// <summary>Records only terminal observations.</summary>
    public void Add(OperationObservation value)
    {
        Prune(); if (value.Outcome == OperationOutcome.Active || value.Elapsed < TimeSpan.Zero || window.Any(x => x.Value.OperationId == value.OperationId)) return;
        window.Enqueue((value, clock.GetTimestamp())); while (window.Count > 1024) window.Dequeue();
    }
    /// <summary>Reset only this observer's measurement window.</summary>
    public void Reset() => window.Clear();
    /// <summary>Mean/max/p95 per operation; empty inputs remain explicit.</summary>
    public IReadOnlyList<(string Operation, int Count, double MeanMs, double MaxMs, double P95Ms)> Read()
    {
        Prune(); return window.Select(x => x.Value).GroupBy(x => x.Operation).Select(group =>
        {
            double[] durations = group.Select(x => x.Elapsed.TotalMilliseconds).Order().ToArray();
            return (group.Key, durations.Length, durations.Average(), durations[^1], durations[(int)Math.Ceiling(durations.Length * .95) - 1]);
        }).ToArray();
    }
    /// <summary>Terminal outcome counts in the same bounded interval, including cancellation and timeout.</summary>
    public IReadOnlyList<(string Operation, int Success, int Error, int Cancelled, int Timeout)> Outcomes()
    {
        Prune(); return window.Select(x => x.Value).GroupBy(x => x.Operation).Select(group =>
            (group.Key, group.Count(x => x.Outcome == OperationOutcome.Success), group.Count(x => x.Outcome == OperationOutcome.Error),
                group.Count(x => x.Outcome == OperationOutcome.Cancelled), group.Count(x => x.Outcome == OperationOutcome.Timeout))).ToArray();
    }
    private void Prune()
    { while (window.TryPeek(out var entry) && clock.GetElapsedTime(entry.Stamp) > Interval) window.Dequeue(); }
}
