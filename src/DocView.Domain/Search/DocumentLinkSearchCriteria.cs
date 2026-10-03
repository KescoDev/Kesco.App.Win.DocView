namespace DocView.Domain;

/// <summary>Searches bases/results of one selected document, directly or through all authorized link levels.</summary>
public sealed class DocumentRelationCriterion : DocumentCriterion
{
    /// <summary>Positive selected document identity, preserved from the legacy ID attribute.</summary>
    public int DocumentId { get; }
    /// <summary>Results may be bases of the selected document.</summary>
    public bool Bases { get; }
    /// <summary>Use transitive bases rather than only direct bases.</summary>
    public bool AllBases { get; }
    /// <summary>Results may derive from the selected document.</summary>
    public bool Results { get; }
    /// <summary>Use transitive results rather than only direct results.</summary>
    public bool AllResults { get; }
    /// <summary>Captures at least one enabled direction; two directions combine with OR.</summary>
    public DocumentRelationCriterion(int documentId, bool bases = true, bool allBases = false,
        bool results = true, bool allResults = false)
    {
        if (documentId <= 0) throw new ArgumentOutOfRangeException(nameof(documentId));
        if (!bases && !results) throw new ArgumentException("A relation direction must be enabled.");
        DocumentId = documentId; Bases = bases; AllBases = allBases; Results = results; AllResults = allResults;
    }
}

/// <summary>Presence/absence of an authorized basis or result whose type belongs to the explicitly selected union.</summary>
/// <remarks>DIV-025 distinguishes an initially empty selector (any linked type) from missing catalog selections (empty set).</remarks>
public sealed class LinkedDocumentTypeCriterion : DocumentCriterion
{
    /// <summary>True filters basis documents; false filters resulting documents.</summary>
    public bool Basis { get; }
    /// <summary>True requires an authorized linked document; false applies the exact negative predicate.</summary>
    public bool Exists { get; }
    /// <summary>Null means any linked type; a captured selection is resolved at execution time.</summary>
    public DocumentTypeCriterion? Types { get; }
    /// <summary>Captures direction and an optional immutable type-selection union.</summary>
    public LinkedDocumentTypeCriterion(bool basis, bool exists, DocumentTypeCriterion? types = null)
    { Basis = basis; Exists = exists; Types = types; }
}
