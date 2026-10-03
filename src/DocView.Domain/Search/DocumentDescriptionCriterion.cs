namespace DocView.Domain;

/// <summary>Literal description substrings with the legacy comma-list AND/OR contract.</summary>
/// <remarks>Used by XML searches. Preserves source text and whitespace; commas delimit entries, not wildcards.
/// DIV-011 permits literal punctuation and apostrophes; title/number alphabet equivalence does not apply.
/// Owns a bounded immutable list. Empty entries are invalid and must be explicitly reviewed before omission.</remarks>
public sealed class DocumentDescriptionCriterion : DocumentCriterion
{
    /// <summary>Exact original comma-separated value for review and persistence.</summary>
    public string Value { get; }
    /// <summary>Owned literal entries in original order, without trimming or alphabet conversion.</summary>
    public IReadOnlyList<string> Terms { get; }
    /// <summary>True requires every substring; false requires at least one, as the legacy default.</summary>
    public bool RequireAll { get; }

    /// <summary>Captures a nonempty description list before provider execution.</summary>
    public DocumentDescriptionCriterion(string value, bool requireAll = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length is < 1 or > 4000) throw new ArgumentException("Description input requires 1–4000 characters.", nameof(value));
        var terms = value.Split(',');
        if (terms.Length > 128 || terms.Any(t => t.Length == 0)) throw new ArgumentException("Invalid description list.", nameof(value));
        Value = value; Terms = Array.AsReadOnly(terms); RequireAll = requireAll;
    }
}
