namespace DocView.Domain;

/// <summary>Business metadata searched with the approved title/number character equivalence.</summary>
public enum DocumentTextField
{
    /// <summary>Explicit title, with type-name fallback when the title is empty.</summary>
    Title,
    /// <summary>Document number, including an explicit missing-number criterion.</summary>
    Number
}

/// <summary>Position of a literal fragment; XML number searches retain their legacy two-edge rule.</summary>
public enum DocumentTextPosition
{
    /// <summary>Fragment anywhere; default for newly constructed conditions.</summary>
    Contains,
    /// <summary>Fragment at the start of the complete value.</summary>
    Prefix,
    /// <summary>Fragment at either edge, as legacy document-number XML specifies.</summary>
    PrefixOrSuffix
}

/// <summary>Immutable literal title/number condition; preserves input independently of provider search copies.</summary>
/// <remarks>Empty title requests an explicit nonempty title, without type fallback. Empty number is valid
/// only with missingNumber; it matches an empty stored number. DIV-011/012 govern literal matching and
/// character equivalence. Application never receives SQL fragments or database functions.</remarks>
public sealed class DocumentTextCriterion : DocumentCriterion
{
    /// <summary>Metadata field whose business matching rules apply.</summary>
    public DocumentTextField Field { get; }
    /// <summary>Exact decoded input; neither trimming nor character substitution changes this value.</summary>
    public string Value { get; }
    /// <summary>Literal fragment position; does not permit user wildcard syntax.</summary>
    public DocumentTextPosition Position { get; }
    /// <summary>Explicit request for a document without a number.</summary>
    public bool MissingNumber { get; }

    /// <summary>Rejects ambiguous empty-number and unsupported field/mode combinations before execution.</summary>
    public DocumentTextCriterion(DocumentTextField field, string value,
        DocumentTextPosition position = DocumentTextPosition.Contains, bool missingNumber = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!Enum.IsDefined(field) || !Enum.IsDefined(position)) throw new ArgumentOutOfRangeException(nameof(field));
        if (value.Length > 4000 || field == DocumentTextField.Title && (missingNumber || position == DocumentTextPosition.PrefixOrSuffix)
            || field == DocumentTextField.Number && (missingNumber != (value.Length == 0)))
            throw new ArgumentException("Invalid document text criterion.", nameof(value));
        Field = field; Value = value; Position = position; MissingNumber = missingNumber;
    }
}

/// <summary>Approved title/number equivalence for non-SQL adapters; not a general transliteration or destination normalization.</summary>
/// <remarks>Matches the current database search-copy replacements (DIV-012). SQL uses its existing function;
/// contract tests compare this pure implementation with that function. Neither whitespace nor punctuation changes.</remarks>
public static class DocumentSearchEquivalence
{
    /// <summary>Returns a search copy; callers keep the original value for display/storage.</summary>
    public static string Normalize(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        const string source = "ЁКЕНХВАРОСМТŠŽÕÖÔÄÀÂÜÙÛËÉÈÊÎÏÇŸŇ";
        const string target = "ekehxbapocmtszoooaaauuueeeeiicyn";
        return string.Create(value.Length, value, (output, input) =>
        {
            for (int i = 0; i < input.Length; i++)
            {
                int match = source.IndexOf(char.ToUpperInvariant(input[i]));
                output[i] = match < 0 ? input[i] : target[match];
            }
        });
    }
}
