namespace DocView.Domain;

/// <summary>Read-only source of the main search result grid, with an explicit owner and accounting-display scope.</summary>
/// <remarks>The owner is not an authorization grant. Providers recheck their original authorized views.
/// Organization affects accounting marks only; it must not become an implicit filter on search results.</remarks>
public abstract record SearchResultsContext : DocumentReadContext
{
    /// <summary>Owner of the found root or saved-query node; read marks refer to this employee.</summary>
    public int EmployeeId { get; }
    /// <summary>Optional organization for displayed accounting marks, independent of result membership.</summary>
    public int? OrganizationId { get; }
    private protected SearchResultsContext(int employeeId, int? organizationId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        if (organizationId is <= 0) throw new ArgumentOutOfRangeException(nameof(organizationId));
        EmployeeId = employeeId; OrganizationId = organizationId;
    }
}

/// <summary>Requires membership in the SID-authorized persisted found set; never fabricates a work placement.</summary>
public sealed record FoundDocumentContext : SearchResultsContext
{
    /// <summary>Captures the selected root; a substituted employee does not bypass the original found view's SID restriction.</summary>
    public FoundDocumentContext(int employeeId, int? organizationId = null) : base(employeeId, organizationId) { }
}

/// <summary>Reviewed read-only query for an owned document chooser, independent of both saved queries and persisted Found.</summary>
/// <remarks>Used by DocBlock's nested search. EmployeeId must be the actual operator; it is rechecked by providers,
/// not trusted as an access grant. Replace describes the predicate compiler mode and never authorizes a write.</remarks>
public sealed record AdHocQueryDocumentContext : SearchResultsContext
{
    /// <summary>Immutable predicates after XML review and any explicit omission/unrestricted-search confirmation.</summary>
    public FoundCriteriaSearch Query { get; }
    /// <summary>Captures only a read query; Add/Intersect mutations are invalid for this chooser.</summary>
    public AdHocQueryDocumentContext(int employeeId, FoundCriteriaSearch query, int? organizationId = null) : base(employeeId, organizationId)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Mode != FoundSearchMode.Replace) throw new ArgumentException("A document chooser requires a read-only query.", nameof(query));
        Query = query;
    }
}

/// <summary>Read-only preview of one direct relation from a still-authorized nested-search result.</summary>
/// <remarks>DIV-051 separates the preview target from the selected anchor. Providers must check the origin query,
/// source document, current directed relation and target visibility on each read; target need not match the origin
/// predicates. A nested origin is deliberately impossible, bounding the scope to one direct relation.</remarks>
public sealed record SearchLinkedPreviewContext : SearchResultsContext
{
    /// <summary>Reviewed source query, including its actual operator identity.</summary>
    public AdHocQueryDocumentContext Origin { get; }
    /// <summary>Selected result whose current query membership is required.</summary>
    public int SourceDocumentId { get; }
    /// <summary>Only this linked target may be read through this scope.</summary>
    public int TargetDocumentId { get; }
    /// <summary>Direction of the clicked source link; a Both/unrestricted relation is not accepted.</summary>
    public CatalogLinkDirection Direction { get; }
    /// <summary>Captures one direct navigation without granting access or changing the selected result.</summary>
    public SearchLinkedPreviewContext(AdHocQueryDocumentContext origin, int sourceDocumentId, int targetDocumentId, CatalogLinkDirection direction)
        : base((origin ?? throw new ArgumentNullException(nameof(origin))).EmployeeId, origin.OrganizationId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceDocumentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetDocumentId);
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) throw new ArgumentOutOfRangeException(nameof(direction));
        Origin = origin; SourceDocumentId = sourceDocumentId; TargetDocumentId = targetDocumentId; Direction = direction;
    }
}

/// <summary>Read-only execution of a reviewed saved-query snapshot, independent of persisted found-set mutations.</summary>
/// <remarks>Legacy FoundNode.LoadDocs/GetQueryDocs reads this query directly. Providers require the query to
/// remain authorized and its original XML unchanged, then evaluate the captured predicates against visible documents.
/// The application, not this model, parses XML and obtains any omission/unrestricted-search confirmation.</remarks>
public sealed record SavedQueryDocumentContext : SearchResultsContext
{
    /// <summary>Original identity/name/XML; never log the XML or user-supplied name.</summary>
    public SavedQuerySnapshot Snapshot { get; }
    /// <summary>Immutable reviewed predicates; the Replace mode is a compiler contract and performs no write here.</summary>
    public FoundCriteriaSearch Query { get; }
    /// <summary>Rejects invalid source identities and oversized snapshots before any read is dispatched.</summary>
    public SavedQueryDocumentContext(int employeeId, SavedQuerySnapshot snapshot, FoundCriteriaSearch query, int? organizationId = null)
        : base(employeeId, organizationId)
    {
        ArgumentNullException.ThrowIfNull(snapshot); ArgumentNullException.ThrowIfNull(query);
        if (snapshot.Id <= 0 || snapshot.Xml.Length is < 1 or > 262144 || query.Mode != FoundSearchMode.Replace)
            throw new ArgumentException("Invalid saved-query read snapshot.");
        Snapshot = snapshot; Query = query;
    }
}
