using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Source NumericIntervalSearchForm/DateIntervalSearchForm radio selection.</summary>
public enum SearchIntervalMode
{
    /// <summary>Both inclusive bounds use one value.</summary>
    Equal,
    /// <summary>Only the inclusive upper bound is present.</summary>
    AtMost,
    /// <summary>Only the inclusive lower bound is present.</summary>
    AtLeast,
    /// <summary>Both independently edited inclusive bounds are present.</summary>
    Range,
    /// <summary>The source option explicitly permits absent bounds.</summary>
    Missing
}

/// <summary>Detached interval editor draft, independent of WPF date controls and XML mutation.</summary>
/// <remarks>Used by source-shaped owned condition dialogs. Opening infers the source radio mode but never writes
/// XML. Cancel discards this object. Today resolves once for visible calendar fields while its selected symbolic
/// checkbox remains Today on OK. Search evaluation retains its own captured day. Raw malformed input is retained
/// for correction, never guessed as another date. Numeric commas follow source FillElement normalization only.</remarks>
public sealed class SearchIntervalEditorState
{
    /// <summary>Whether this is a calendar condition rather than a numeric interval.</summary>
    public bool IsDate { get; }
    /// <summary>Source HasEmpty capability: document date and distribution-date subconditions only.</summary>
    public bool AllowsMissing { get; }
    /// <summary>Selected source comparison, changed only by explicit editor interaction.</summary>
    public SearchIntervalMode Mode { get; set; }
    /// <summary>Equal value, independent from the other source text/date fields.</summary>
    public string Equal { get; set; }
    /// <summary>Inclusive upper value in AtMost mode.</summary>
    public string AtMost { get; set; }
    /// <summary>Inclusive lower value in AtLeast mode.</summary>
    public string AtLeast { get; set; }
    /// <summary>Inclusive lower range value.</summary>
    public string Minimum { get; set; }
    /// <summary>Inclusive upper range value.</summary>
    public string Maximum { get; set; }
    /// <summary>Today checkbox for Equal; ignored in other modes.</summary>
    public bool EqualToday { get; set; }
    /// <summary>Today checkbox for AtMost; ignored in other modes.</summary>
    public bool AtMostToday { get; set; }
    /// <summary>Today checkbox for AtLeast; ignored in other modes.</summary>
    public bool AtLeastToday { get; set; }

    /// <summary>Captures the source XML values and a caller-supplied local date; no system clock or UI dependency.</summary>
    public SearchIntervalEditorState(SearchEditorOption option, DateTime today)
    {
        var source = SearchSourceCatalog.Find(option.Name);
        if (source?.LegacyEditor is not ("NumericIntervalSearchForm" or "DateIntervalSearchForm"))
            throw new ArgumentException("This condition has no source interval editor.", nameof(option));
        IsDate = source.LegacyEditor == "DateIntervalSearchForm";
        AllowsMissing = IsDate && option.Name is "Дата" or "Image.SpreadOutWhen" or "Image.NotSpreadOutWhen";
        string min = option.Attributes.GetValueOrDefault("min") ?? "", max = option.Attributes.GetValueOrDefault("max") ?? "";
        Mode = min.Length == 0 && max.Length == 0 ? AllowsMissing ? SearchIntervalMode.Missing : SearchIntervalMode.Equal :
            min.Length == 0 ? SearchIntervalMode.AtMost : max.Length == 0 ? SearchIntervalMode.AtLeast :
            min == max ? SearchIntervalMode.Equal : SearchIntervalMode.Range;
        string Visible(string value) => IsDate && (value.Length == 0 || value == "Today") ? today.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) : value;
        Equal = AtLeast = Minimum = Visible(min); AtMost = Maximum = Visible(max);
        EqualToday = IsDate && min == "Today" && max == "Today" && Mode == SearchIntervalMode.Equal;
        AtMostToday = IsDate && max == "Today" && Mode == SearchIntervalMode.AtMost;
        AtLeastToday = IsDate && min == "Today" && Mode == SearchIntervalMode.AtLeast;
    }

    /// <summary>Produces a two-field patch on OK; empty values remove their bound through the editor port.</summary>
    /// <remarks>Search-specific units, range ordering and SQL date limits remain in the existing analyzer/Domain
    /// contracts. This method owns only source editor formatting, radio selection and symbolic Today mapping.</remarks>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        if (!Enum.IsDefined(Mode) || Mode == SearchIntervalMode.Missing && !AllowsMissing)
            throw new ArgumentException("Режим интервала недоступен для этого условия.");
        string Value(string value, bool symbolic = false)
        {
            if (!IsDate) return value.Replace(',', '.').Trim();
            if (symbolic) return "Today";
            if (!DateTime.TryParseExact(value, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException("Укажите существующую дату в формате дд.ММ.гггг.");
            return date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        }
        (string min, string max) = Mode switch
        {
            SearchIntervalMode.Equal => (Value(Equal, EqualToday), Value(Equal, EqualToday)),
            SearchIntervalMode.AtMost => ("", Value(AtMost, AtMostToday)),
            SearchIntervalMode.AtLeast => (Value(AtLeast, AtLeastToday), ""),
            SearchIntervalMode.Range => (Value(Minimum), Value(Maximum)),
            _ => ("", "")
        };
        return new Dictionary<string, string> { ["min"] = min, ["max"] = max };
    }
}
