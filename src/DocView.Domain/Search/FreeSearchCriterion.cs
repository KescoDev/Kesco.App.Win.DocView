using System.Globalization;

namespace DocView.Domain;

/// <summary>Free search requiring catalog-aware interpretation inside the provider's found-set transaction.</summary>
/// <remarks>The original input and lexical spans survive interpretation. Providers preserve legacy type/title
/// recognition before date/number classification, with approved DIV-016/017 lexical/date corrections.</remarks>
public sealed class FreeSearchCriterion(string value) : DocumentCriterion
{
    /// <summary>Validated immutable input, never SQL or a pre-expanded list of matching document IDs.</summary>
    public FreeSearchInput Input { get; } = new(value);
}

/// <summary>DIV-017 explicit calendar-date recognition for free search, independent of current date and culture.</summary>
public static class FreeSearchDate
{
    /// <summary>Recognizes only dd.MM.yyyy or yyyy-MM-dd; invalid/other formats remain literal number candidates.</summary>
    public static bool TryParse(string value, out DateTime date) => DateTime.TryParseExact(value,
        ["dd.MM.yyyy", "yyyy-MM-dd"], CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
}
