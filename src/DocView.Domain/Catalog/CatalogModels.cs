using System.Globalization;

namespace DocView.Domain;

/// <summary>Recognizable archive grouping, independent of operator identity and work-folder ownership.</summary>
public enum CatalogGrouping
{
    /// <summary>Ungrouped archive root.</summary>
    None,
    /// <summary>Person followed by type hierarchy.</summary>
    PersonType,
    /// <summary>Type hierarchy followed by person.</summary>
    TypePerson,
    /// <summary>Person only.</summary>
    Person,
    /// <summary>Type hierarchy only.</summary>
    Type
}
/// <summary>Legacy catalog segment meaning; person zero represents absent/sole-current-organization links.</summary>
public enum CatalogAxis
{
    /// <summary>Counterparty or context-dependent zero person.</summary>
    Person,
    /// <summary>Document type, replaced when moving down its hierarchy.</summary>
    Type
}
/// <summary>A validated path component; it does not confer visibility or permission.</summary>
public sealed record CatalogSegment(CatalogAxis Axis, int Id);

/// <summary>Strict legacy catalog path codec, used by navigation, persistence and share confirmations.</summary>
/// <remarks>At most one L and one T, varchar(50) compatible. A type child replaces T;
/// it does not append another T. Malformed/unknown paths never silently become root.</remarks>
public sealed record CatalogPath
{
    /// <summary>Original canonical ASCII contract sent to legacy-compatible provider operations.</summary>
    public string Value { get; }
    /// <summary>Immutable grouped components, excluding the root marker.</summary>
    public IReadOnlyList<CatalogSegment> Segments { get; }
    /// <summary>Root archive context, not a work folder.</summary>
    public static CatalogPath Root { get; } = Parse("|");
    /// <summary>Optional selected person; zero has a context-dependent internal/no-person meaning.</summary>
    public int? PersonId => Segments.FirstOrDefault(x => x.Axis == CatalogAxis.Person)?.Id;
    /// <summary>Selected type at the current nested-set level.</summary>
    public int? TypeId => Segments.FirstOrDefault(x => x.Axis == CatalogAxis.Type)?.Id;
    /// <summary>Which grouping components this path has consumed.</summary>
    public string Order => string.Concat(Segments.Select(x => x.Axis == CatalogAxis.Person ? "L" : "T"));
    private CatalogPath(string value, CatalogSegment[] segments) { Value = value; Segments = Array.AsReadOnly(segments); }
    /// <summary>Rejects unsupported kinds, duplicate axes, overlong values and nonnumeric identities before adapter calls.</summary>
    public static CatalogPath Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        if (value.Length is < 1 or > 50 || value[0] != '|') throw new ArgumentException("Invalid catalog path.", nameof(value));
        if (value == "|") return new(value, []);
        if (value.Length < 5 || value[1] != '\\') throw new ArgumentException("Invalid catalog path.", nameof(value));
        var parts = value[2..].Split('\\');
        if (parts.Length > 2) throw new ArgumentException("Invalid catalog path.", nameof(value));
        var segments = new List<CatalogSegment>();
        foreach (string part in parts)
        {
            if (part.Length < 3 || part[1] != ':' || part[0] is not ('L' or 'T') ||
                part[2..].Any(c => c is < '0' or > '9') ||
                !int.TryParse(part.AsSpan(2), NumberStyles.None, CultureInfo.InvariantCulture, out int id) || part[0] == 'T' && id == 0)
                throw new ArgumentException("Invalid catalog segment.", nameof(value));
            var axis = part[0] == 'L' ? CatalogAxis.Person : CatalogAxis.Type;
            if (segments.Any(x => x.Axis == axis)) throw new ArgumentException("Duplicate catalog axis.", nameof(value));
            segments.Add(new(axis, id));
        }
        string canonical = "|" + string.Concat(segments.Select(x => $"\\{(x.Axis == CatalogAxis.Person ? 'L' : 'T')}:{x.Id}"));
        return new(canonical, segments.ToArray());
    }
    /// <summary>Adds the next grouping or replaces an existing type component for a nested type.</summary>
    public CatalogPath With(CatalogAxis axis, int id)
    {
        if (!Enum.IsDefined(axis) || id < 0 || axis == CatalogAxis.Type && id == 0) throw new ArgumentOutOfRangeException(nameof(id));
        var parts = Segments.ToList(); int index = parts.FindIndex(x => x.Axis == axis);
        if (index >= 0) parts[index] = new(axis, id); else parts.Add(new(axis, id));
        return Parse("|" + string.Concat(parts.Select(x => $"\\{(x.Axis == CatalogAxis.Person ? 'L' : 'T')}:{x.Id}")));
    }
    /// <inheritdoc />
    public override string ToString() => Value;
    /// <summary>Canonical path identity, independent of the materialized segment collection.</summary>
    public bool Equals(CatalogPath? other) => other?.Value == Value;
    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
}

/// <summary>Only catalog preferences; other settings must survive a catalog write unchanged.</summary>
/// <remarks>Null organization requires an explicit all-organizations permission. Date codes retain
/// the database Filter2Date contract (zero disables; 1..6 select calendar periods).</remarks>
public sealed record CatalogPreferences
{
    /// <summary>Current archive organization, distinct from path person and executing employee.</summary>
    public int? CurrentOrganizationId { get; }
    /// <summary>First/second catalog grouping; None displays the ungrouped root.</summary>
    public CatalogGrouping Grouping { get; }
    /// <summary>Include nested types and intermediate grouping documents.</summary>
    public bool IncludeSublevels { get; }
    /// <summary>Legacy document-date calendar period.</summary>
    public int DocumentDateFilter { get; }
    /// <summary>Legacy image-archive-date calendar period.</summary>
    public int ArchiveDateFilter { get; }
    /// <summary>Legacy serialized grouping, shared by path validation and provider mapping.</summary>
    public string Order => Grouping switch { CatalogGrouping.PersonType => "LT", CatalogGrouping.TypePerson => "TL", CatalogGrouping.Person => "L", CatalogGrouping.Type => "T", _ => "" };
    /// <summary>Captures immutable validated preferences without a clock or database connection.</summary>
    public CatalogPreferences(int? currentOrganizationId, CatalogGrouping grouping = CatalogGrouping.PersonType,
        bool includeSublevels = false, int documentDateFilter = 0, int archiveDateFilter = 0)
    {
        if (currentOrganizationId is <= 0 || !Enum.IsDefined(grouping) || documentDateFilter is < 0 or > 6 || archiveDateFilter is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(currentOrganizationId));
        CurrentOrganizationId = currentOrganizationId; Grouping = grouping; IncludeSublevels = includeSublevels;
        DocumentDateFilter = documentDateFilter; ArchiveDateFilter = archiveDateFilter;
    }
    /// <summary>Tests grouping compatibility independently of whether a referenced catalog entry still exists.</summary>
    public bool Accepts(CatalogPath path) => Order.StartsWith(path.Order, StringComparison.Ordinal);
    /// <summary>Controls list eligibility, preserving leaf-only vs descendant display rules.</summary>
    public bool ShowsDocuments(CatalogPath path) => Accepts(path) && (IncludeSublevels || path.Order == Order);
    /// <summary>Strict conversion of a persisted grouping, without silently replacing corrupt settings.</summary>
    public static CatalogGrouping ParseGrouping(string value) => value switch
    { "LT" => CatalogGrouping.PersonType, "TL" => CatalogGrouping.TypePerson, "L" => CatalogGrouping.Person, "T" => CatalogGrouping.Type, "" => CatalogGrouping.None, _ => throw new ArgumentException("Unsupported catalog grouping.") };
}

/// <summary>Visible catalog node roles; obsolete WinForms controls do not enter this contract.</summary>
public enum CatalogNodeKind
{
    /// <summary>Named document type.</summary>
    Type,
    /// <summary>Unnamed grouping represented by its type synonyms.</summary>
    SynonymGroup,
    /// <summary>Legal entity linked to an authorized document.</summary>
    Organization,
    /// <summary>Physical person linked to an authorized document.</summary>
    Person,
    /// <summary>No linked person in the all-organizations context.</summary>
    NoPerson,
    /// <summary>Only the current organization is linked.</summary>
    Internal
}
/// <summary>One authorized lazily expandable catalog item; replacing type paths differs from adding group components.</summary>
public sealed record CatalogNode(CatalogPath Path, string Caption, CatalogNodeKind Kind, bool HasChildren);
/// <summary>Bounded ordered child page with an explicit look-ahead indicator.</summary>
public sealed record CatalogNodePage(IReadOnlyList<CatalogNode> Items, bool HasMore);
/// <summary>Authorized catalog row with legacy read/accounting observations, without work-membership assumptions.</summary>
public sealed record CatalogDocument(int DocumentId, int TypeId, string TypeName, string Title, string Number, DateTime? DocumentDate,
    string Description, bool IsRead, int? MainImageId, string AccountingMarks);
/// <summary>A document page never contains the whole archive merely to render the first viewport.</summary>
public sealed record CatalogDocumentPage(IReadOnlyList<CatalogDocument> Items, bool HasMore)
{
    /// <summary>The original server display limit was reached; visual pages cover only that returned set.</summary>
    public bool ReachedOriginalLimit { get; init; }
}
/// <summary>Registered operator and existing preferences; missing preferences require an explicit initialization workflow.</summary>
public sealed record CatalogSession(int EmployeeId, CatalogPreferences? Preferences)
{
    /// <summary>Authorized name of the existing current organization; absence never selects a replacement organization.</summary>
    public string? CurrentOrganizationCaption { get; init; }
}
/// <summary>Resolved valid context or explicit reason for failure; absence never broadens authorization.</summary>
public sealed record CatalogResolution(CatalogPath? Path, string? Reason, IReadOnlyList<CatalogPath>? Route = null)
{
    /// <summary>Independently observed session after original server-owned filter change; never a client settings write.</summary>
    public CatalogSession? ReconciledSession { get; init; }
}

/// <summary>Catalogs used by search/property pickers; each provider supplies its own authorized source.</summary>
public enum LookupKind
{
    /// <summary>Organizations available for the current operator's archive settings.</summary>
    CurrentOrganization,
    /// <summary>Document types, including hierarchy/synonym selectors.</summary>
    DocumentType,
    /// <summary>Authorized legal/physical persons.</summary>
    Person,
    /// <summary>Current selectable employee directory.</summary>
    Employee,
    /// <summary>Recorded image storage catalog.</summary>
    Storage,
    /// <summary>Printed-form identities and original names.</summary>
    PrintedForm,
    /// <summary>Active stamp identities; selection does not confer stamping rights.</summary>
    Stamp,
    /// <summary>Person territory directory.</summary>
    Territory,
    /// <summary>Legal organization forms.</summary>
    OrganizationForm,
    /// <summary>Nested person themes.</summary>
    PersonTheme,
    /// <summary>Open business-project hierarchy.</summary>
    BusinessProject,
    /// <summary>Financial transaction types.</summary>
    FinancialType,
    /// <summary>Accounting identities; absent external names remain explicit IDs.</summary>
    Accounting
}
/// <summary>One stable catalog identity; zero is allowed only for the explicitly authorized all-organizations entry.</summary>
public sealed record LookupEntry(int Id, string Caption);
/// <summary>Bounded lookup result, which may retain missing selected identities outside its current page.</summary>
public sealed record LookupPage(IReadOnlyList<LookupEntry> Items, bool HasMore);
/// <summary>Neutral outcome of settings/share mutation; read reconciliation is required after unknown failures.</summary>
public enum CatalogWriteOutcome
{
    /// <summary>Confirmed settings/grant operation; not a promise of a common client transaction.</summary>
    Completed,
    /// <summary>The captured settings no longer match authoritative state.</summary>
    ContextChanged,
    /// <summary>The principal has no unique registered employee.</summary>
    NoOperator,
    /// <summary>The selected organization/all-organizations context is unavailable.</summary>
    OrganizationDenied,
    /// <summary>The confirmed recipient no longer exists.</summary>
    RecipientMissing,
    /// <summary>A selected type or person has disappeared.</summary>
    PathMissing
}
/// <summary>Confirmed write with count; share never changes ownership or work placements.</summary>
public sealed record CatalogWriteReceipt(CatalogWriteOutcome Outcome, int ChangedCount = 0);
/// <summary>Exact confirmed share intent; the original server operation owns selection and grants after a non-atomic preflight.</summary>
public sealed record CatalogShareRequest(CatalogPath Path, CatalogPreferences Preferences, int RecipientId);
/// <summary>Authorized related-document direction for DocumentNode navigation.</summary>
public enum CatalogLinkDirection
{
    /// <summary>Documents from which the selected document derives.</summary>
    Bases,
    /// <summary>Documents derived from the selected document.</summary>
    Results,
    /// <summary>Pinned document root lists the union of its direct bases and results.</summary>
    Both
}
