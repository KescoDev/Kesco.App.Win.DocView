namespace DocView.Domain;

/// <summary>Searches for named printed-form images, or for any printed form when no names are supplied.</summary>
/// <remarks>Names are exact catalog names in the executing operator's language, not substrings or normalized
/// document titles. DIV-020 quantifies each existence/absence separately: RequireAll is AND, otherwise OR.
/// Empty input tests any positive printed-form ID, including one missing from the name catalog, as legacy does.</remarks>
public sealed class PrintedFormCriterion : DocumentCriterion
{
    /// <summary>Original semicolon-delimited list; retained without trimming or character conversion.</summary>
    public string Value { get; }
    /// <summary>Owned immutable names. An empty collection means any printed form; explicit empty entries remain names.</summary>
    public IReadOnlyList<string> Names { get; }
    /// <summary>True searches for existence; false for absence of each selected name.</summary>
    public bool Exists { get; }
    /// <summary>True requires every name's condition, false at least one.</summary>
    public bool RequireAll { get; }
    /// <summary>Captures the bounded legacy name list before any catalog or image lookup.</summary>
    public PrintedFormCriterion(bool exists, string value = "", bool requireAll = false)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length > 4000) throw new ArgumentException("Printed form list is too long.", nameof(value));
        string[] names = value.Length == 0 ? [] : value.Split(';');
        if (names.Length > 128) throw new ArgumentException("Printed form name capacity exceeded.", nameof(value));
        Value = value; Names = Array.AsReadOnly(names); Exists = exists; RequireAll = requireAll;
    }
}
