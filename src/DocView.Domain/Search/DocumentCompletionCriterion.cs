namespace DocView.Domain;

/// <summary>Legacy completed/incomplete search predicate, with DIV-015 whole-condition employee conjunction.</summary>
/// <remarks>This is search membership, not a stored status. DIV-013/014 corrupt records retain legacy matches
/// and receive separate diagnostics. Incomplete is the original independent predicate, not the complement.</remarks>
public sealed class DocumentCompletionCriterion : DocumentCriterion
{
    /// <summary>Selects the completed predicate; false selects legacy incomplete without employee filtering.</summary>
    public bool Completed { get; }
    /// <summary>Actual signature authors (not employees represented by substitution); empty means any author.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Every selected author must satisfy the entire completion predicate; otherwise any author suffices.</summary>
    public bool EveryEmployee { get; }
    /// <summary>Captures immutable employee identities and rejects unsupported typed incomplete subfilters.</summary>
    public DocumentCompletionCriterion(bool completed, IReadOnlyList<int>? employees = null, bool everyEmployee = false)
    {
        employees ??= [];
        if (!completed && (employees.Count != 0 || everyEmployee)) throw new ArgumentException("Incomplete has no employee subfilter.");
        Employees = employees.Count == 0 ? [] : new DocumentIdsCriterion(employees).Ids;
        Completed = completed; EveryEmployee = everyEmployee;
    }
}

/// <summary>Owned neutral search projection of a form, document completion authors and each image's annulment authors.</summary>
/// <remarks>Used by the simulator and rule tests, not to load all production images into the UI.
/// Only type-1 document signatures and type-2 image signatures belong here. Caller collections are copied.
/// This snapshot intentionally accepts damaged legacy states so search can retain them and report integrity errors.</remarks>
public sealed class DocumentCompletionSnapshot
{
    private readonly HashSet<int> completionAuthors;
    private readonly HashSet<int>[] imageAnnulmentAuthors;
    /// <summary>Whether a physical electronic form exists in this snapshot.</summary>
    public bool HasElectronicForm { get; }
    /// <summary>Any associated image in this snapshot; also used by synthetic content-existence searches.</summary>
    public bool HasImages => imageAnnulmentAuthors.Length != 0;
    /// <summary>DIV-013 missing content, independent of the main-image pointer.</summary>
    public bool ContentMissing => !HasElectronicForm && imageAnnulmentAuthors.Length == 0;
    /// <summary>DIV-014 completion signature without the electronic form it signs.</summary>
    public bool SignatureWithoutForm => !HasElectronicForm && completionAuthors.Count > 0;
    /// <summary>Captures only facts needed for completion predicates, without signature contents or infrastructure references.</summary>
    public DocumentCompletionSnapshot(bool hasElectronicForm, IReadOnlyList<int> completionAuthors,
        IReadOnlyList<IReadOnlyList<int>> imageAnnulmentAuthors)
    {
        ArgumentNullException.ThrowIfNull(completionAuthors); ArgumentNullException.ThrowIfNull(imageAnnulmentAuthors);
        if (completionAuthors.Any(x => x <= 0) || imageAnnulmentAuthors.Any(x => x is null || x.Any(id => id <= 0)))
            throw new ArgumentException("Expected positive signature author identities.");
        HasElectronicForm = hasElectronicForm;
        this.completionAuthors = completionAuthors.ToHashSet();
        this.imageAnnulmentAuthors = imageAnnulmentAuthors.Select(x => x.ToHashSet()).ToArray();
    }
    /// <summary>Evaluates original completed/incomplete membership, except for approved DIV-015 grouping.</summary>
    /// <remarks>Empty image collections preserve legacy universal quantification. With no employee restriction,
    /// different authors may annul different images; a specific author must have annulled every image.</remarks>
    public bool Matches(DocumentCompletionCriterion criterion)
    {
        if (!criterion.Completed) return HasElectronicForm ? completionAuthors.Count == 0 : imageAnnulmentAuthors.Any(x => x.Count == 0);
        bool By(int author) => completionAuthors.Contains(author) || !HasElectronicForm && imageAnnulmentAuthors.All(x => x.Contains(author));
        if (criterion.Employees.Count == 0) return completionAuthors.Count > 0 || !HasElectronicForm && imageAnnulmentAuthors.All(x => x.Count > 0);
        return criterion.EveryEmployee ? criterion.Employees.All(By) : criterion.Employees.Any(By);
    }
}
