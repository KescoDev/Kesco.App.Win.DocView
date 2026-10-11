using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DocView.Application;

namespace DocView.Presentation.Core;

public enum ManagementSource { All, Sql, Components }
public enum ManagementImportance { All, WarningsAndErrors, Errors }
public enum ManagementExecutionState { All, Active, Completed }
public enum ManagementQuickFilter { Custom, AllEvents, AllErrors, WarningsAndErrors, AllSql, SqlErrors, SqlWarningsAndErrors, SlowSql }

/// <summary>One immutable semantic/presentation state; strings are session-only plain text, never expressions.</summary>
public sealed record ManagementFilters
{
    public const int MaximumQueryLength = 16384;
    public ManagementSource Source { get; init; }
    public ManagementImportance Importance { get; init; }
    public ManagementPreset Presentation { get; init; } = ManagementPreset.Normal;
    public ManagementExecutionState State { get; init; }
    public ImmutableArray<string> ComponentIds { get; init; } = [];
    public ImmutableArray<string> ConnectionIds { get; init; } = [];
    public ImmutableArray<string> DatabaseKeys { get; init; } = [];
    public string ComponentContains { get; init; } = "";
    public string ConnectionSearch { get; init; } = "";
    public string SqlText { get; init; } = "";
    public string Search { get; init; } = "";
    public double? DurationGreaterThan { get; init; }
    public Guid? OperationId { get; init; }
    public DateTimeOffset? Since { get; init; }
    public DateTimeOffset? Until { get; init; }
    public ManagementQuickFilter Quick { get; init; }
    public bool HasSqlConditions => !ConnectionIds.IsDefaultOrEmpty || !DatabaseKeys.IsDefaultOrEmpty
        || DurationGreaterThan is not null || SqlText.Length != 0 || ConnectionSearch.Length != 0;

    public ManagementFilters Validate()
    {
        if (!Enum.IsDefined(Source) || !Enum.IsDefined(Importance) || !Enum.IsDefined(State) || !Enum.IsDefined(Presentation)
            || !Enum.IsDefined(Quick) || DurationGreaterThan is { } ms && (!double.IsFinite(ms) || ms < 0)
            || Since > Until) throw new ArgumentException("FilterValueInvalid");
        foreach (string query in new[] { Search, SqlText, ConnectionSearch, ComponentContains })
            if (query is null || query.Length > MaximumQueryLength) throw new ArgumentException("FilterQueryLimit16384");
        static ImmutableArray<string> Selectors(ImmutableArray<string> values)
        {
            if (values.IsDefault) return [];
            if (values.Length > 128 || values.Any(x => x is null || x.Length > 160)) throw new ArgumentException("FilterSelectorLimit");
            return values.Distinct(StringComparer.Ordinal).ToImmutableArray();
        }
        var result = this with { ComponentIds = Selectors(ComponentIds), ConnectionIds = Selectors(ConnectionIds), DatabaseKeys = Selectors(DatabaseKeys) };
        if (result.DatabaseKeys.Any(x => x is not ("DS_doc" or "DS_user" or "DS_person" or "DS_buh"))) throw new ArgumentException("FilterDatabaseInvalid");
        if (result.Presentation == ManagementPreset.SqlOnly) result = result with { Presentation = ManagementPreset.All, Source = ManagementSource.Sql };
        if (result.HasSqlConditions) result = result with { Source = ManagementSource.Sql };
        if (result.Source != ManagementSource.Components) result = result with { ComponentIds = [], ComponentContains = "" };
        return result;
    }
    /// <summary>Explicit All/components source clears every SQL-only condition.</summary>
    public ManagementFilters SelectSource(ManagementSource source) => (source == ManagementSource.Sql
        ? this with { Source = source, ComponentIds = [], ComponentContains = "", Quick = ManagementQuickFilter.Custom }
        : this with { Source = source, ConnectionIds = [], DatabaseKeys = [], DurationGreaterThan = null,
            SqlText = "", ConnectionSearch = "", Quick = ManagementQuickFilter.Custom,
            ComponentIds = source == ManagementSource.Components ? ComponentIds : [],
            ComponentContains = source == ManagementSource.Components ? ComponentContains : "" }).Validate();
    /// <summary>Explicit whole-condition replacement, never a toggle over stale predicates.</summary>
    public static ManagementFilters ForQuick(ManagementQuickFilter quick, ManagementPreset presentation, double slowThreshold = 1000)
        => new ManagementFilters
        {
            Source = quick is ManagementQuickFilter.AllSql or ManagementQuickFilter.SqlErrors or ManagementQuickFilter.SqlWarningsAndErrors or ManagementQuickFilter.SlowSql
                ? ManagementSource.Sql : ManagementSource.All,
            Importance = quick is ManagementQuickFilter.AllErrors or ManagementQuickFilter.SqlErrors ? ManagementImportance.Errors
                : quick is ManagementQuickFilter.WarningsAndErrors or ManagementQuickFilter.SqlWarningsAndErrors ? ManagementImportance.WarningsAndErrors : ManagementImportance.All,
            Presentation = quick is ManagementQuickFilter.AllEvents or ManagementQuickFilter.AllSql ? ManagementPreset.All : presentation,
            State = quick == ManagementQuickFilter.SlowSql ? ManagementExecutionState.Completed : ManagementExecutionState.All,
            DurationGreaterThan = quick == ManagementQuickFilter.SlowSql ? slowThreshold : null, Quick = quick
        }.Validate();
    /// <summary>Finite, culture-aware decimal milliseconds; thousands/grouping are not silently reinterpreted.</summary>
    public static bool TryDuration(string text, out double? duration)
    {
        duration = null; if (string.IsNullOrWhiteSpace(text)) return true;
        bool parsed = double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out double value)
            || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        if (!parsed || !double.IsFinite(value) || value < 0) return false;
        duration = value; return true;
    }
    public static string ComponentId(string component) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(component)));
}

/// <summary>Detached edits. Nothing changes in the view until Commit; Escape simply drops this object.</summary>
public sealed class ManagementFilterDraft(ManagementFilters initial)
{
    private ManagementFilters value = initial;
    public ManagementFilters Value { get => value; set => this.value = value == initial ? value : value with { Quick = ManagementQuickFilter.Custom }; }
    public void Commit(ManagementView view) => view.Apply(Value);
}

public sealed record ManagementConnectionChoice(string Id, string DatabaseKey, string Server, string Database, string Status, string Raw);
public sealed record ManagementViewResult(ManagementEvent[] Rows, int Collected, int HiddenByConditions, int HiddenByPresentation,
    int Folded, int CoalescedLifecycle, int MissingDuration, long Retired);
