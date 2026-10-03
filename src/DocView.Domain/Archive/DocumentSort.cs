namespace DocView.Domain;

/// <summary>Allowed shared DocGrid fields; providers translate these identities into their own expressions.</summary>
public enum DocumentSortField
{
    /// <summary>Archive document identity, independent of Work membership.</summary>
    DocumentId,
    /// <summary>Displayed title including the source type fallback.</summary>
    Title,
    /// <summary>Localized document type caption.</summary>
    TypeName,
    /// <summary>Original document number without search normalization.</summary>
    Number,
    /// <summary>Nullable business document date.</summary>
    DocumentDate,
    /// <summary>Nullable latest Work message timestamp; absent outside Work.</summary>
    MessageAt,
    /// <summary>Observed read state, not an authorization capability.</summary>
    IsRead,
    /// <summary>Displayed accounting marks in the captured organization scope.</summary>
    AccountingMarks,
    /// <summary>Displayed descriptive metadata.</summary>
    Description
}

/// <summary>One prioritized sort key. A false Ascending flag means descending, as in the first legacy header click.</summary>
public sealed record DocumentSortTerm(DocumentSortField Field, bool Ascending);

/// <summary>Immutable, bounded ordering for the full authorized list, applied before pagination.</summary>
/// <remarks>Used by workspace controllers and document providers. No SQL/text fragments cross this contract.
/// Empty means the source's default. Providers append their stable row identity; see DIV-053.</remarks>
public sealed class DocumentSort : IEquatable<DocumentSort>
{
    /// <summary>Source default ordering, with no user-selected fields.</summary>
    public static DocumentSort Default { get; } = new([]);
    /// <summary>Read-only priority order, first key first.</summary>
    public IReadOnlyList<DocumentSortTerm> Terms { get; }
    /// <summary>Copies at most five unique, defined fields; invalid profiles never become SQL.</summary>
    public DocumentSort(IEnumerable<DocumentSortTerm> terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var values = terms.Take(6).ToArray();
        if (values.Length > 5 || values.Any(x => x is null || !Enum.IsDefined(x.Field)) ||
            values.Select(x => x.Field).Distinct().Count() != values.Length)
            throw new ArgumentException("Invalid document ordering.", nameof(terms));
        Terms = Array.AsReadOnly(values);
    }
    /// <summary>Preserves SelectDataGrid's DESC-first, primary-toggle, secondary-promote and five-key limit.</summary>
    public DocumentSort Click(DocumentSortField field)
    {
        if (!Enum.IsDefined(field)) throw new ArgumentOutOfRangeException(nameof(field));
        var previous = Terms.FirstOrDefault(x => x.Field == field);
        bool ascending = previous is not null && (Terms[0].Field == field ? !previous.Ascending : previous.Ascending);
        return new(new[] { new DocumentSortTerm(field, ascending) }.Concat(Terms.Where(x => x.Field != field)).Take(5));
    }
    /// <inheritdoc />
    public bool Equals(DocumentSort? other) => other is not null && Terms.SequenceEqual(other.Terms);
    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is DocumentSort other && Equals(other);
    /// <inheritdoc />
    public override int GetHashCode() { var hash = new HashCode(); foreach (var term in Terms) hash.Add(term); return hash.ToHashCode(); }
}
