namespace DocView.Domain;

/// <summary>Legacy employee name/login query normalization shared by SQL and the explicit directory simulator.</summary>
/// <remarks>EmployeeParser accepts one to three name parts and replaces visually similar Cyrillic letters
/// for the database's RL columns. This is not transliteration. The picker searches one expression at a time.</remarks>
public sealed class EmployeeSearch
{
    /// <summary>Name parts after initial splitting; punctuation removal is disabled for B08 literal input.</summary>
    public IReadOnlyList<string> Words { get; }
    /// <summary>Parts with visual Cyrillic/Latin equivalents, matched to RL name columns.</summary>
    public IReadOnlyList<string> Folded { get; }
    /// <summary>Explicit empty-input browsing is paged by the provider.</summary>
    public bool Browse { get; }
    /// <summary>Captures a bounded search expression; unsupported part counts match no employees.</summary>
    /// <param name="preserveLiterals">B08 opt-in keeps punctuation in the search copy; existing mailing-list callers retain their contract.</param>
    /// <param name="query">One expression; the owning editor separates multiple employee expressions.</param>
    public EmployeeSearch(string query, bool preserveLiterals = false)
    {
        ArgumentNullException.ThrowIfNull(query);
        if(query.Length>200)throw new ArgumentException("Employee search too long.",nameof(query));
        Browse=string.IsNullOrWhiteSpace(query);
        const string removed="]\\*+?|{[()^$#%'";
        string cleaned=new(query.Where(c=>preserveLiterals||!removed.Contains(c)).Select(c=>c=='.'?' ':c).ToArray());
        Words=cleaned.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        Folded=Words.Select(Fold).ToArray();
    }
    /// <summary>Reproduces Replacer.ReplaceRusLat for the directory's precomputed RL fields.</summary>
    public static string Fold(string text)
    {
        return new string(text.Select(c=>char.ToUpperInvariant(c) switch
        {'Ё'=>'e','К'=>'k','Е'=>'e','Н'=>'h','Х'=>'x','В'=>'b','А'=>'a','Р'=>'p','О'=>'o','С'=>'c','М'=>'m','Т'=>'t',_=>c}).ToArray());
    }
}
