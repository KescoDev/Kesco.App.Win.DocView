namespace DocView.Domain;

/// <summary>Optional business-project condition on a linked counterparty.</summary>
public enum PersonProjectFilter
{
    /// <summary>No business-project restriction.</summary>
    None,
    /// <summary>Any non-null recorded business project.</summary>
    Assigned,
    /// <summary>No recorded business project.</summary>
    Unassigned,
    /// <summary>Explicit project or its inclusive descendants.</summary>
    Selected
}

/// <summary>All attribute filters apply to one authorized linked person, not to different counterparties.</summary>
/// <remarks>Used only in the advanced ЛицаКонтрагенты search mode. Organization/physical/bank selections
/// combine with OR; the remaining selected attributes combine with AND. No display names or SQL are stored.</remarks>
public sealed class PersonAttributeFilters
{
    /// <summary>Accept organizations (legacy person type 1).</summary>
    public bool Organization { get; }
    /// <summary>Accept individuals (legacy person type 2).</summary>
    public bool Physical { get; }
    /// <summary>Accept persons with a nonempty bank identifier.</summary>
    public bool Bank { get; }
    /// <summary>Accounting verification; null means either state, including legacy both flags.</summary>
    public bool? Checked { get; }
    /// <summary>Optional explicit registration territory.</summary>
    public int? TerritoryId { get; }
    /// <summary>Optional explicit legal organization form.</summary>
    public int? OrganizationFormId { get; }
    /// <summary>Any selected responsible employee may match.</summary>
    public IReadOnlyList<int> ResponsibleEmployees { get; }
    /// <summary>True applies the theme condition; an empty list means absence of all non-employee person types.</summary>
    public bool FilterThemes { get; }
    /// <summary>Explicit person-theme selectors, unioned.</summary>
    public IReadOnlyList<int> Themes { get; }
    /// <summary>Include inclusive descendants of each theme.</summary>
    public bool ThemeDescendants { get; }
    /// <summary>Selected business-project condition.</summary>
    public PersonProjectFilter ProjectFilter { get; }
    /// <summary>Explicit selected project, present only for Selected.</summary>
    public int? ProjectId { get; }
    /// <summary>Include inclusive descendants of the selected project.</summary>
    public bool ProjectDescendants { get; }

    /// <summary>Captures bounded immutable filters and rejects a condition that would otherwise silently vanish.</summary>
    public PersonAttributeFilters(bool organization = false, bool physical = false, bool bank = false,
        bool? @checked = null, int? territoryId = null, int? organizationFormId = null,
        IReadOnlyList<int>? responsibleEmployees = null, bool filterThemes = false, IReadOnlyList<int>? themes = null,
        bool themeDescendants = false, PersonProjectFilter projectFilter = PersonProjectFilter.None,
        int? projectId = null, bool projectDescendants = false)
    {
        if (territoryId is <= 0 || organizationFormId is <= 0 || projectId is <= 0) throw new ArgumentOutOfRangeException(nameof(territoryId));
        if (!Enum.IsDefined(projectFilter) || (projectFilter == PersonProjectFilter.Selected) != projectId.HasValue)
            throw new ArgumentException("Selected project requires its explicit identity.");
        Organization = organization; Physical = physical; Bank = bank; Checked = @checked;
        TerritoryId = territoryId; OrganizationFormId = organizationFormId;
        ResponsibleEmployees = responsibleEmployees is { Count: > 0 } ? new DocumentIdsCriterion(responsibleEmployees).Ids : Array.Empty<int>();
        Themes = themes is { Count: > 0 } ? new DocumentIdsCriterion(themes).Ids : Array.Empty<int>();
        FilterThemes = filterThemes; ThemeDescendants = themeDescendants;
        ProjectFilter = projectFilter; ProjectId = projectId; ProjectDescendants = projectDescendants;
        if (!organization && !physical && !bank && @checked is null && territoryId is null && organizationFormId is null &&
            ResponsibleEmployees.Count == 0 && !filterThemes && projectFilter == PersonProjectFilter.None)
            throw new ArgumentException("Advanced person condition has no effective filters.");
    }
}

/// <summary>Counterparty search either by linked identities or by one linked person's attribute group.</summary>
public sealed class PersonSearchCriterion : DocumentCriterion
{
    /// <summary>Explicit linked-person identities for simple mode.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Simple mode requires each selected person, allowing different link rows.</summary>
    public bool RequireAll { get; }
    /// <summary>Advanced same-person attributes, or null for the simple identity mode.</summary>
    public PersonAttributeFilters? Attributes { get; }
    /// <summary>Captures a nonempty simple identity condition.</summary>
    public PersonSearchCriterion(IReadOnlyList<int> ids, bool requireAll = false)
    { Ids = new DocumentIdsCriterion(ids).Ids; RequireAll = requireAll; }
    /// <summary>Captures an advanced condition; legacy value identities are intentionally unused in this mode.</summary>
    public PersonSearchCriterion(PersonAttributeFilters attributes)
    { ArgumentNullException.ThrowIfNull(attributes); Attributes = attributes; Ids = Array.Empty<int>(); }
}
