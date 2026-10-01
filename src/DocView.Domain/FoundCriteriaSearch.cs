namespace DocView.Domain;

/// <summary>Closed set of database-neutral document predicates; a query combines predicates with AND.</summary>
public abstract class DocumentCriterion
{
    private protected DocumentCriterion() { }
}

/// <summary>Matches any listed ID, or all IDs when legacy list mode is AND (distinct IDs then match nothing).</summary>
public sealed class DocumentIdsCriterion : DocumentCriterion
{
    /// <summary>Immutable, positive, distinct document identities.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Legacy list conjunction; never reinterpret different IDs as OR.</summary>
    public bool RequireAll { get; }
    /// <summary>Captures bounded identities before a search can be dispatched.</summary>
    public DocumentIdsCriterion(IReadOnlyList<int> ids, bool requireAll = false)
    {
        Ids = new FoundIdSearch(ids, FoundSearchMode.Replace).DocumentIds;
        RequireAll = requireAll;
    }
}

/// <summary>Document date predicate with inclusive lower and exclusive upper day boundary, or missing-date matching.</summary>
/// <remarks>Bounds are local calendar values without timezone conversion. Reversed intervals match nothing,
/// as in legacy DateOption; null dates match only the explicit missing-date predicate.</remarks>
public sealed class DocumentDateCriterion : DocumentCriterion
{
    /// <summary>Inclusive midnight lower bound; null means no lower bound.</summary>
    public DateTime? From { get; }
    /// <summary>Exclusive midnight upper bound; null means no upper bound.</summary>
    public DateTime? Until { get; }
    /// <summary>When both bounds are absent, match only documents with no date.</summary>
    public bool Missing => From is null && Until is null;
    /// <summary>Captures calendar bounds without accepting non-midnight timestamps.</summary>
    public DocumentDateCriterion(DateTime? from, DateTime? until)
    {
        if (from?.TimeOfDay > TimeSpan.Zero || until?.TimeOfDay > TimeSpan.Zero)
            throw new ArgumentException("Expected calendar-day boundaries.");
        From = from.HasValue ? DateTime.SpecifyKind(from.Value, DateTimeKind.Unspecified) : null;
        Until = until.HasValue ? DateTime.SpecifyKind(until.Value, DateTimeKind.Unspecified) : null;
    }
}

/// <summary>Document must have an authorized work membership for the explicit employee or current operator.</summary>
/// <remarks>DIV-009 gives old and current XML names the same employee semantics. This predicate never grants
/// work/document access; providers retain their existing authorization and resolve null to the executing operator.</remarks>
public sealed class DocumentWorkCriterion : DocumentCriterion
{
    /// <summary>Explicit positive employee identity, or null for the current executing operator.</summary>
    public int? EmployeeId { get; }
    /// <summary>Rejects invalid identities rather than silently widening the search to another employee.</summary>
    public DocumentWorkCriterion(int? employeeId = null)
    {
        if (employeeId is <= 0) throw new ArgumentOutOfRangeException(nameof(employeeId));
        EmployeeId = employeeId;
    }
}

/// <summary>Captured AND query for current-principal found-set operations; contains no XML, SQL or UI objects.</summary>
public sealed class FoundCriteriaSearch
{
    /// <summary>Immutable ordered predicates. Empty means an explicitly acknowledged unrestricted query.</summary>
    public IReadOnlyList<DocumentCriterion> Criteria { get; }
    /// <summary>Atomic operation on the current principal's found set.</summary>
    public FoundSearchMode Mode { get; }
    /// <summary>Bounds query complexity and requires explicit opt-in for a query with no predicates.</summary>
    public FoundCriteriaSearch(IReadOnlyList<DocumentCriterion> criteria, FoundSearchMode mode, bool allowUnrestricted = false)
    {
        ArgumentNullException.ThrowIfNull(criteria);
        if (criteria.Count > 128 || criteria.Any(x => x is null) ||
            criteria.OfType<DocumentIdsCriterion>().Sum(x => x.Ids.Count) + criteria.OfType<ImageDistributionCriterion>().Sum(x => x.Employees.Count) +
            criteria.OfType<DocumentCompletionCriterion>().Sum(x => x.Employees.Count) + criteria.OfType<DocumentTypeCriterion>().Sum(x => x.Selections.Count) + criteria.OfType<ImageActorCriterion>().Sum(x=>x.Employees.Count) +
            criteria.OfType<MessageSearchCriterion>().Sum(x => x.Senders.Count + x.Recipients.Count) +
            criteria.OfType<RecordedEditorCriterion>().Sum(x => x.Employees.Count) + criteria.OfType<ContractCuratorCriterion>().Sum(x => x.Employees.Count) +
            criteria.OfType<LinkedDocumentTypeCriterion>().Sum(x => x.Types?.Selections.Count ?? 0) +
            criteria.OfType<SignatureSearchCriterion>().Sum(x => x.Ids.Count) +
            criteria.OfType<PersonSearchCriterion>().Sum(x => x.Ids.Count + (x.Attributes?.ResponsibleEmployees.Count ?? 0) + (x.Attributes?.Themes.Count ?? 0)) > 10000)
            throw new ArgumentException("Search criterion capacity exceeded.", nameof(criteria));
        if (criteria.Count == 0 && !allowUnrestricted) throw new ArgumentException("Unrestricted search requires acknowledgement.", nameof(criteria));
        if (criteria.OfType<FreeSearchCriterion>().Sum(x => x.Input.Tokens.Count) > 128)
            throw new ArgumentException("Free search token capacity exceeded.", nameof(criteria));
        if (criteria.OfType<DocumentDescriptionCriterion>().Sum(x => x.Terms.Count) > 128)
            throw new ArgumentException("Description term capacity exceeded.", nameof(criteria));
        if (criteria.OfType<PrintedFormCriterion>().Sum(x => x.Names.Count) > 128)
            throw new ArgumentException("Printed form name capacity exceeded.", nameof(criteria));
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        Criteria = Array.AsReadOnly(criteria.ToArray()); Mode = mode;
    }
}
