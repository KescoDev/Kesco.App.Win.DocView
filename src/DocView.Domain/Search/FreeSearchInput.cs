namespace DocView.Domain;

/// <summary>Lexical role of an original free-search fragment; no database-dependent interpretation is implied.</summary>
public enum FreeSearchTokenKind
{
    /// <summary>Literal text still requiring type/title/date/number interpretation.</summary>
    Term,
    /// <summary>A complete standalone service word, such as от or from.</summary>
    ServiceWord,
    /// <summary>Explicit number prefix №, # or literal No. at the start of a whitespace-delimited token.</summary>
    NumberMarker
}

/// <summary>Original input span used by search review; text is never rewritten or SQL-escaped here.</summary>
public sealed record FreeSearchToken(FreeSearchTokenKind Kind, string Text, int Start, int Length);

/// <summary>Bounded lexical analysis of a free-search input with approved DIV-016 token boundaries.</summary>
/// <remarks>Used by XML criterion review and catalog-aware free-search providers.
/// Preserves the entire original string, punctuation and token offsets. Only whitespace splits words.
/// No guessing of dates, character folding, SQL escaping or database access belongs to this step.
/// A single linear scan owns immutable token storage; callers can run it on the existing search queue.</remarks>
public sealed class FreeSearchInput
{
    /// <summary>Exact source value, including whitespace, for review and later persistence.</summary>
    public string Original { get; }
    /// <summary>Ordered immutable fragments; spaces remain recoverable from Original and offsets.</summary>
    public IReadOnlyList<FreeSearchToken> Tokens { get; }

    /// <summary>Rejects oversized or semantically empty input while retaining every non-service literal.</summary>
    /// <remarks>No. retains the legacy case-sensitive spelling. Marker recognition occurs only at a token's
    /// beginning; embedded marker-like text remains part of the identifier. Attached marker remainders
    /// remain literal terms even when their spelling resembles a service word.</remarks>
    public FreeSearchInput(string original)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (original.Length is < 2 or > 4000) throw new ArgumentException("Free search requires 2–4000 characters.", nameof(original));
        Original = original;
        var tokens = new List<FreeSearchToken>();
        for (int position = 0; position < original.Length;)
        {
            if (char.IsWhiteSpace(original[position])) { position++; continue; }
            int start = position;
            while (position < original.Length && !char.IsWhiteSpace(original[position])) position++;
            int length = position - start;
            var word = original.AsSpan(start, length);
            int markerLength = word[0] is '№' or '#' ? 1 : word.StartsWith("No.", StringComparison.Ordinal) ? 3 : 0;
            if (markerLength != 0)
            {
                Add(FreeSearchTokenKind.NumberMarker, start, markerLength);
                if (length > markerLength) Add(FreeSearchTokenKind.Term, start + markerLength, length - markerLength);
            }
            else
            {
                bool service = word.Equals("от", StringComparison.OrdinalIgnoreCase) || word.Equals("ot", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("oт", StringComparison.OrdinalIgnoreCase) || word.Equals("оt", StringComparison.OrdinalIgnoreCase) ||
                    word.Equals("from", StringComparison.OrdinalIgnoreCase);
                Add(service ? FreeSearchTokenKind.ServiceWord : FreeSearchTokenKind.Term, start, length);
            }
        }
        if (!tokens.Any(t => t.Kind == FreeSearchTokenKind.Term))
            throw new ArgumentException("Free search has no literal terms.", nameof(original));
        Tokens = tokens.AsReadOnly();

        void Add(FreeSearchTokenKind kind, int start, int length)
        {
            if (tokens.Count == 128) throw new ArgumentException("Free search token capacity exceeded.", nameof(original));
            tokens.Add(new(kind, original.Substring(start, length), start, length));
        }
    }
}
