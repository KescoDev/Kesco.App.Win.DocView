namespace DocView.Domain;

/// <summary>Исходное сопоставление PersonBlock по началу слов среди недавних лиц, независимое от полного справочника.</summary>
/// <remarks>First word may begin the name or follow a space; every later word must follow a space. The source's
/// visual Cyrillic/Latin folding is shared with EmployeeSearch.Fold. Raw input remains unchanged outside this copy.</remarks>
public sealed class RecentPersonSearch
{
    /// <summary>Приведённые к одному регистру фрагменты слов; пустой ввод не совпадает с недавними лицами и оставляет действие полного справочника явным.</summary>
    public IReadOnlyList<string> Words { get; }
    /// <summary>Фиксирует не более 32 буквальных фрагментов слов без отбрасывания специальных символов SQL.</summary>
    public RecentPersonSearch(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 4000) throw new ArgumentException("Person search is too long.", nameof(text));
        var words = EmployeeSearch.Fold(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 32) throw new ArgumentException("Too many person search words.", nameof(text));
        Words = Array.AsReadOnly(words);
    }
}
