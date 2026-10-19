using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Recognizes only canonical typed column metadata, preserving a bounded sort-priority suffix.</summary>
public static class DocumentColumnCaption
{
    /// <summary>Arbitrary SQL/user captions never become translations; input must be a known field's source literal.</summary>
    public static bool TryTranslate(DocumentSortField field, string? source, string language, out string caption)
    {
        caption = source ?? "";
        if (!Enum.IsDefined(field) || !OperatorLanguage.IsSupported(language) || source is null) return false;
        string canonical = DocumentColumnDraft.CaptionFor(field);
        string suffix = "";
        if (source != canonical)
        {
            if (source.Length != canonical.Length + 4 || !source.StartsWith(canonical, StringComparison.Ordinal) ||
                source[canonical.Length] != ' ' || source[canonical.Length + 1] != '[' ||
                source[canonical.Length + 2] is < '1' or > '5' || source[^1] != ']') return false;
            suffix = source[canonical.Length..];
        }
        caption = UiTextCatalog.Translate(canonical, language) + suffix;
        return true;
    }
}
