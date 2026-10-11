using System.Diagnostics;
using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Bounded observer projection. Collection and protected file admission do not depend on these conditions.</summary>
public sealed class ManagementView
{
    private readonly Queue<ManagementEvent> history = new();
    private ManagementEvent[]? frozen;
    private long frozenTick;
    private ManagementFilters filters = new();
    public ManagementFilters Filters => filters;
    public double LastSlowThreshold { get; set; } = 1000;
    public int Count => history.Count;
    public long Retired { get; private set; }
    public bool Paused => frozen is not null;
    public void Apply(ManagementFilters value)
    { var validated = value.Validate(); filters = validated; if (validated.DurationGreaterThan is { } threshold) LastSlowThreshold = threshold; }
    public ManagementFilterDraft BeginDraft() => new(filters);
    public void ApplyQuick(ManagementQuickFilter quick, double? slowThreshold = null)
    {
        double threshold = slowThreshold ?? LastSlowThreshold;
        var next = ManagementFilters.ForQuick(quick, filters.Presentation, threshold);
        Apply(next); if (quick == ManagementQuickFilter.SlowSql) LastSlowThreshold = threshold;
    }
    public void SelectSource(ManagementSource source) => Apply(filters.SelectSource(source));
    public void ResetFilters() => Apply(new() { Presentation = filters.Presentation });
    public void Add(IEnumerable<ManagementEvent> events)
    {
        foreach (var item in events) { history.Enqueue(item); while (history.Count > 4096) { history.Dequeue(); Retired++; } }
    }
    public void TogglePause()
    { if (frozen is null) { frozen = history.ToArray(); frozenTick = Stopwatch.GetTimestamp(); } else frozen = null; }
    public ManagementEvent[] Related(Guid? id) => id is null ? [] : Snapshot().Where(x => x.OperationId == id).TakeLast(32).ToArray();
    private ManagementEvent[] Snapshot() => frozen ?? history.ToArray();
    public IReadOnlyList<(string Id, string Name)> Components() => Snapshot().Select(x => x.Component).Distinct(StringComparer.Ordinal)
        .Order(StringComparer.Ordinal).Select(x => (ManagementFilters.ComponentId(x), x)).ToArray();
    public IReadOnlyList<ManagementConnectionChoice> Connections() => Snapshot().Where(IsSql)
        .GroupBy(ConnectionSelector, StringComparer.Ordinal).Select(group =>
        {
            var row = group.Last(); return new ManagementConnectionChoice(group.Key, Field(row, "DatabaseKey"),
                Field(row, "ConnectionServer"), Field(row, "ConnectionDatabase"), ConnectionStatus(row), Field(row, "ConnectionString"));
        }).OrderBy(x => x.DatabaseKey, StringComparer.Ordinal).ThenBy(x => x.Server, StringComparer.Ordinal)
        .ThenBy(x => x.Database, StringComparer.Ordinal).ThenBy(x => x.Id, StringComparer.Ordinal).ToArray();
    public ManagementEvent[] Rows() => Project().Rows;
    public ManagementViewResult Project()
    {
        ManagementEvent[] snapshot = Snapshot(); var state = filters;
        IEnumerable<ManagementEvent> lifecycle = snapshot;
        if (state.Source == ManagementSource.Sql || state.State != ManagementExecutionState.All)
        {
            // A terminal event supersedes its start, even if the terminal event would not match Active.
            var commands = new Dictionary<string, ManagementEvent>(StringComparer.OrdinalIgnoreCase);
            var operations = new Dictionary<Guid, ManagementEvent>(); var other = new List<ManagementEvent>();
            foreach (var row in snapshot)
            {
                if (IsSqlCommand(row)) { string id = Field(row, "CommandId"); commands[id] = commands.TryGetValue(id, out var previous) ? Latest(previous, row) : row; }
                else if (state.State != ManagementExecutionState.All && row.EventId == 3100 && row.OperationId is { } operation)
                    operations[operation] = operations.TryGetValue(operation, out var previous) ? Latest(previous, row) : row;
                else other.Add(row);
            }
            lifecycle = commands.Values.Concat(operations.Values).Concat(other).OrderBy(x => x.Sequence);
        }
        var current = lifecycle.ToArray(); int missing = 0;
        var matched = new List<ManagementEvent>();
        var componentKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        var connectionKeys = new Dictionary<(string Database, string Identity, string Status), string>();
        long now = frozen is null ? Stopwatch.GetTimestamp() : frozenTick;
        foreach (var row in current)
        {
            string componentId = "";
            if (state.Source == ManagementSource.Components && !state.ComponentIds.IsEmpty
                && !componentKeys.TryGetValue(row.Component, out componentId!)) componentKeys[row.Component] = componentId = ManagementFilters.ComponentId(row.Component);
            string connectionId = "";
            if (!state.ConnectionIds.IsEmpty)
            {
                var key = (Field(row, "DatabaseKey"), Field(row, "ConnectionIdentity"), ConnectionStatus(row));
                if (!connectionKeys.TryGetValue(key, out connectionId!)) connectionKeys[key] = connectionId = ConnectionSelector(row);
            }
            if (!MatchesExceptDuration(row, state, componentId, connectionId)) continue;
            double? duration = Duration(row, now);
            if (state.DurationGreaterThan is { } threshold)
            {
                if (state.State != ManagementExecutionState.Active && !Terminal(row)) continue;
                if (duration is null) { missing++; continue; }
                if (duration <= threshold) continue;
            }
            if (Field(row, "Outcome") == "Active" && duration is { } elapsed)
            {
                var fields = new Dictionary<string, string>(row.Properties) { ["ElapsedMs"] = elapsed.ToString("R", CultureInfo.InvariantCulture), ["DurationKind"] = "ActiveMonotonic" };
                ManagementEvent? projection = null;
                if (row.ProtectedProjection is { } safe)
                    projection = safe with { Properties = new Dictionary<string, string>(safe.Properties)
                        { ["ElapsedMs"] = fields["ElapsedMs"], ["DurationKind"] = "ActiveMonotonic" } };
                matched.Add(row with { Properties = fields, ProtectedProjection = projection });
            }
            else matched.Add(row);
        }
        var presented = matched.Where(x => state.Presentation switch
        {
            ManagementPreset.Brief => IsEffectiveError(x) || x.Level == "Warning" || Terminal(x),
            ManagementPreset.Normal => IsEffectiveError(x) || x.Level is "Warning" or "Information",
            ManagementPreset.Detailed => IsEffectiveError(x) || x.Level is not ("Verbose" or "Trace"),
            _ => true
        }).ToArray();
        IEnumerable<ManagementEvent> rows = presented;
        if (state.Presentation == ManagementPreset.Brief)
            rows = presented.GroupBy(x => (x.Component, x.EventId, x.Level, x.Operation,
                Command: IsSqlCommand(x) ? Field(x, "CommandId") : "",
                Summary: Field(x, "DiagnosticFingerprint") is { Length: > 0 } fp ? fp : x.Message)).Select(group =>
            {
                var latest = group.Last(); var fields = new Dictionary<string, string>(latest.Properties)
                    { ["RepeatCount"] = group.Count().ToString(CultureInfo.InvariantCulture) };
                return latest with { Properties = fields };
            }).OrderBy(x => x.Sequence);
        var result = rows.ToArray();
        return new(result, snapshot.Length, current.Length - matched.Count, matched.Count - presented.Length,
            presented.Length - result.Length, snapshot.Length - current.Length, missing, Retired);
    }
    private static ManagementEvent Latest(ManagementEvent previous, ManagementEvent next)
    {
        if (Terminal(previous) != Terminal(next)) return Terminal(next) ? next : previous;
        int timestamp = previous.Timestamp.CompareTo(next.Timestamp); if (timestamp != 0) return timestamp > 0 ? previous : next;
        if (previous.Readback != next.Readback) return previous.Readback ? next : previous;
        return previous.Sequence > next.Sequence ? previous : next;
    }
    private static bool MatchesExceptDuration(ManagementEvent row, ManagementFilters filter, string componentId, string connectionId)
        => (filter.Source != ManagementSource.Sql || IsSql(row))
        && (filter.Source != ManagementSource.Components || (filter.ComponentIds.IsEmpty || filter.ComponentIds.Contains(componentId))
            && Contains(row.Component, filter.ComponentContains))
        && (filter.Importance == ManagementImportance.All || IsEffectiveError(row) || filter.Importance == ManagementImportance.WarningsAndErrors && row.Level == "Warning")
        && (filter.State == ManagementExecutionState.All || filter.State == ManagementExecutionState.Active && Field(row, "Outcome") == "Active"
            || filter.State == ManagementExecutionState.Completed && Terminal(row))
        && (filter.ConnectionIds.IsEmpty || filter.ConnectionIds.Contains(connectionId))
        && (filter.DatabaseKeys.IsEmpty || filter.DatabaseKeys.Contains(Field(row, "DatabaseKey")))
        && (filter.OperationId is null || row.OperationId == filter.OperationId)
        && (filter.Since is null || row.Timestamp >= filter.Since) && (filter.Until is null || row.Timestamp <= filter.Until)
        && (filter.SqlText.Length == 0 || Available(Field(row, "SafeCommand")) && Contains(Field(row, "SafeCommand"), filter.SqlText))
        && (filter.ConnectionSearch.Length == 0 || Available(Field(row, "ConnectionString")) && Contains(Field(row, "ConnectionString"), filter.ConnectionSearch))
        && (filter.Search.Length == 0 || Contains(row.Message + " " + row.Operation + " " + string.Join(" ", row.Properties.Values), filter.Search));
    private static bool Contains(string value, string query) => value.Contains(query, StringComparison.OrdinalIgnoreCase);
    private static bool Available(string value) => value.Length > 0 && !value.StartsWith("[REDACTED]", StringComparison.Ordinal)
        && !value.StartsWith("[NOT_INSTRUMENTED]", StringComparison.Ordinal) && !value.StartsWith("[RAW_UNAVAILABLE]", StringComparison.Ordinal)
        && !value.StartsWith("[TEXT_UNAVAILABLE", StringComparison.Ordinal);
    public static bool IsEffectiveError(ManagementEvent row) => row.Level is "Error" or "Fatal" or "Critical" || Field(row, "Outcome") is "Error" or "Timeout" || IsSqlDiagnostic(row);
    private static bool Terminal(ManagementEvent row) => Field(row, "Outcome") is "Success" or "Error" or "Timeout" or "Cancelled" || IsSqlDiagnostic(row);
    public static bool IsSqlCommand(ManagementEvent row) => row.EventId == 3101 && Field(row, "CommandId").Length > 0;
    public static bool IsSqlDiagnostic(ManagementEvent row) => row.EventId == 1095
        && Field(row, "DatabaseKey") is "DS_doc" or "DS_user" or "DS_person" or "DS_buh" && Field(row, "FailureKind").Length > 0;
    /// <summary>Typed command observations and existing SQL failure diagnostics, including failed opens before dispatch.</summary>
    public static bool IsSql(ManagementEvent row) => IsSqlCommand(row) || IsSqlDiagnostic(row);
    public static string Field(ManagementEvent row, string key) => row.Properties.TryGetValue(key, out var value) ? value : "";
    public static string ConnectionStatus(ManagementEvent row) => Field(row, "ConnectionStatus") is { Length: > 0 } value ? value : "NotProvided";
    public static string ConnectionSelector(ManagementEvent row) => Field(row, "DatabaseKey") + "/"
        + (Guid.TryParse(Field(row, "ConnectionIdentity"), out var id) ? id.ToString("N") : ConnectionStatus(row));
    public static double? Duration(ManagementEvent row, long now)
    {
        if (Field(row, "Outcome") == "Active" && !row.Readback
            && long.TryParse(Field(row, "StartTick"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long start)
            && long.TryParse(Field(row, "Frequency"), NumberStyles.Integer, CultureInfo.InvariantCulture, out long frequency)
            && frequency == Stopwatch.Frequency && start > 0 && start <= now)
            return (now - start) * 1000d / frequency;
        return double.TryParse(Field(row, "ElapsedMs"), NumberStyles.Float, CultureInfo.InvariantCulture, out double duration)
            && double.IsFinite(duration) && duration >= 0 ? duration : null;
    }
    // Legacy API adapters update this same state; no second filter layer survives migration.
    public ManagementPreset Preset { get => filters.Presentation; set => Apply(value == ManagementPreset.SqlOnly
        ? filters with { Source = ManagementSource.Sql, ComponentIds = [], ComponentContains = "", Quick = ManagementQuickFilter.Custom }
        : filters with { Presentation = value, Quick = ManagementQuickFilter.Custom }); }
    public string Search { get => filters.Search; set => Apply(filters with { Search = value, Quick = ManagementQuickFilter.Custom }); }
    public string Component { get => filters.ComponentContains; set => Apply(filters.SelectSource(ManagementSource.Components) with { ComponentContains = value }); }
    public string DatabaseKey { get => string.Join(",", filters.DatabaseKeys); set => Apply(filters with { DatabaseKeys = value.Length == 0 ? [] : [value], Quick = ManagementQuickFilter.Custom }); }
    public bool ErrorsOnly { get => filters.Importance == ManagementImportance.Errors; set => Apply(filters with { Importance = value ? ManagementImportance.Errors : ManagementImportance.All, Quick = ManagementQuickFilter.Custom }); }
    public bool ActiveOnly { get => filters.State == ManagementExecutionState.Active; set => Apply(filters with { State = value ? ManagementExecutionState.Active : ManagementExecutionState.All, Quick = ManagementQuickFilter.Custom }); }
    public double? MinimumDuration { get => filters.DurationGreaterThan; set => Apply(filters with { DurationGreaterThan = value, Quick = ManagementQuickFilter.Custom }); }
    public Guid? OperationId { get => filters.OperationId; set => Apply(filters with { OperationId = value, Quick = ManagementQuickFilter.Custom }); }
    public DateTimeOffset? Since { get => filters.Since; set => Apply(filters with { Since = value, Quick = ManagementQuickFilter.Custom }); }
    public string MinimumLevel { get => filters.Importance switch { ManagementImportance.Errors => "Error", ManagementImportance.WarningsAndErrors => "Warning", _ => "Verbose" };
        set => Apply(filters with { Importance = value is "Error" or "Fatal" or "Critical" ? ManagementImportance.Errors : value == "Warning" ? ManagementImportance.WarningsAndErrors : ManagementImportance.All, Quick = ManagementQuickFilter.Custom }); }
}
