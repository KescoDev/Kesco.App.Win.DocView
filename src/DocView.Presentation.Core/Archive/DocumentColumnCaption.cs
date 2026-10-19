using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Распознаёт только канонические типизированные метаданные столбцов, сохраняя ограниченный суффикс приоритета сортировки.</summary>
public static class DocumentColumnCaption
{
    /// <summary>Произвольные SQL и пользовательские названия не становятся переводами; вход должен быть исходным литералом известного поля.</summary>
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
