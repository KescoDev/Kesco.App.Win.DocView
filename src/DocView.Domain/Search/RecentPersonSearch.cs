namespace DocView.Domain;

/// <summary>Source PersonBlock word-prefix matching within recently used persons, independent of the full person directory.</summary>
/// <remarks>First word may begin the name or follow a space; every later word must follow a space. The source's
/// visual Cyrillic/Latin folding is shared with EmployeeSearch.Fold. Raw input remains unchanged outside this copy.</remarks>
public sealed class RecentPersonSearch
{
    /// <summary>Folded word fragments; empty input matches no recent person and leaves the full-directory action explicit.</summary>
    public IReadOnlyList<string> Words { get; }
    /// <summary>Captures at most 32 literal word fragments without discarding SQL-special characters.</summary>
    public RecentPersonSearch(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 4000) throw new ArgumentException("Person search is too long.", nameof(text));
        var words = EmployeeSearch.Fold(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length > 32) throw new ArgumentException("Too many person search words.", nameof(text));
        Words = Array.AsReadOnly(words);
    }
}
