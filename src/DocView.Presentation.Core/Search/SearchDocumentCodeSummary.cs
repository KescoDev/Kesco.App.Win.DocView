using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>One editable code-list fragment; numeric values are italic and list conjunctions are regular.</summary>
public sealed record SearchDocumentCodeSummaryPart(string Text, bool Italic);

/// <summary>Plain prefix/suffix and the shared editable code link, without UI controls or XML mutation.</summary>
public sealed record SearchDocumentCodeSummary(string Prefix, IReadOnlyList<SearchDocumentCodeSummaryPart> LinkParts, string Suffix)
{
    /// <summary>Visible bounded link text; the original complete values remain in the owning option.</summary>
    public string LinkText => string.Concat(LinkParts.Select(part => part.Text));
    /// <summary>Visible summary for accessibility and the owning search-selection receipt.</summary>
    public string Caption => Prefix + LinkText + Suffix;
}

/// <summary>Formats the audited document-code criterion's resource wording and list-link roles.</summary>
/// <remarks>Only valid known code lists use this presentation. Unknown/invalid input returns null so the
/// existing generic summary retains its literal fields. No parsing service, SQL, name lookup or edits run here.</remarks>
public static class SearchDocumentCodeSummaryFormatter
{
    /// <summary>Returns the source-shaped code summary, or null for the existing generic presentation.</summary>
    public static SearchDocumentCodeSummary? TryFormat(SearchEditorOption option, CultureInfo? culture = null)
    {
        if (option.Name != "КодДокумента" || !option.Attributes.TryGetValue("value", out string? value) || string.IsNullOrEmpty(value) || value.Length > 110000)
            return null;
        string mode = option.Attributes.GetValueOrDefault("mode") ?? "";
        if (mode.Length > 0 && !mode.Equals("or", StringComparison.OrdinalIgnoreCase) && !mode.Equals("and", StringComparison.OrdinalIgnoreCase)) return null;
        string[] codes = value.Split(',');
        // Original ListOption accepts 1..10 ASCII digits with a nonzero first digit; retain order and duplicates.
        if (codes.Length > 10000 || codes.Any(code => code.Length is < 1 or > 10 || code[0] is < '1' or > '9' || code.Any(c => c is < '0' or > '9')))
            return null;
        bool every = mode.Equals("and", StringComparison.OrdinalIgnoreCase);
        string language = (culture ?? CultureInfo.CurrentUICulture).TwoLetterISOLanguageName;
        string prefix = language switch
        {
            "ru" => codes.Length == 1 ? "документ имеет код " : "документы с кодами ",
            "et" => codes.Length == 1 ? "dokumendi kood" : "dokumendid koodiga",
            _ => codes.Length == 1 ? "document with id " : "documents with ids "
        };
        string conjunction = language == "ru" ? every ? " и " : " или " : every ? " and " : " or ";
        // ListOption replaces a trailing prefix space with colon-space; BuildLabels then adds its plain bracket.
        prefix = (prefix.EndsWith(' ') ? prefix.TrimEnd(' ') + ":" : prefix) + " [";
        var parts = new List<SearchDocumentCodeSummaryPart>();
        int fullLength = codes.Sum(code => code.Length) + conjunction.Length * (codes.Length - 1), displayed = 0;
        int budget = fullLength <= 160 ? 160 : 159;
        for (int index = 0; index < codes.Length; index++)
        {
            int next = codes[index].Length + (index == 0 ? 0 : conjunction.Length);
            if (displayed + next > budget) { parts.Add(new("…", false)); break; }
            if (index != 0) parts.Add(new(conjunction, false));
            parts.Add(new(codes[index], true)); displayed += next;
        }
        return new(prefix, parts.AsReadOnly(), "]");
    }
}
