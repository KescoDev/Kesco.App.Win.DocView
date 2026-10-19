namespace DocView.Domain;

/// <summary>One selected document type with optional similar-type and descendant expansion.</summary>
/// <remarks>Similar types use the legacy catalog relationship, not text similarity. Both flags may be combined.
/// Catalog resolution belongs to the provider; this value neither snapshots IDs nor grants document access.</remarks>
public sealed record DocumentTypeSelection
{
    /// <summary>Positive identity from the document-type catalog.</summary>
    public int TypeId { get; }
    /// <summary>Resolve the catalog's similar types before descendant expansion.</summary>
    public bool Similar { get; }
    /// <summary>Include each resolved type and its descendants.</summary>
    public bool Descendants { get; }
    /// <summary>Captures an explicit selection independently of UI and provider syntax.</summary>
    public DocumentTypeSelection(int typeId, bool similar = false, bool descendants = false)
    {
        if (typeId <= 0) throw new ArgumentOutOfRangeException(nameof(typeId));
        TypeId = typeId; Similar = similar; Descendants = descendants;
    }
}

/// <summary>Union of document-type selections; DIV-018 prevents narrower duplicates from discarding broader ones.</summary>
/// <remarks>Used by XML search and future type pickers. Owns immutable selections, deduplicating only exact
/// ID/flag triples. Resolution occurs at execution against the catalog, within the found-set transaction.</remarks>
public sealed class DocumentTypeCriterion : DocumentCriterion
{
    /// <summary>Every selection contributes to the union, irrespective of input order.</summary>
    public IReadOnlyList<DocumentTypeSelection> Selections { get; }
    /// <summary>Bounds and captures the selections before asynchronous execution.</summary>
    public DocumentTypeCriterion(IReadOnlyList<DocumentTypeSelection> selections)
    {
        ArgumentNullException.ThrowIfNull(selections);
        if (selections.Count is < 1 or > 10000 || selections.Any(s => s is null))
            throw new ArgumentException("Invalid type selections.", nameof(selections));
        Selections = Array.AsReadOnly(selections.Distinct().ToArray());
    }
}
