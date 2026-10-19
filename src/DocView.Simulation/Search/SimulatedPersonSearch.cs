using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Authorized counterparty fixture metadata; the search store copies all caller collections before use.</summary>
public sealed record SimulatedSearchPerson(int Id, int PersonType, bool HasBankCode, bool? Checked,
    int? TerritoryId, IReadOnlyList<int> OrganizationForms, IReadOnlyList<int> ResponsibleEmployees,
    IReadOnlyList<int> Themes, int? BusinessProjectId);

/// <summary>One authorized synthetic theme/project catalog node with inclusive nested-set boundaries.</summary>
public sealed record SimulatedPersonCatalogNode(int Id, int Left, int Right);

/// <summary>Owned counterparties/links/catalogs for B08 simple identity and same-person attribute searches.</summary>
/// <remarks>Catalog expansion happens once per criterion. Does not simulate real permissions, collations,
/// registrations or catalogs; fixtures supply already-authorized facts and non-employee person themes only.</remarks>
internal sealed class SimulatedPersonSearch
{
    private readonly IReadOnlyDictionary<int, int[]> documentPeople;
    private readonly IReadOnlyDictionary<int, SimulatedSearchPerson> people;
    private readonly SimulatedPersonCatalogNode[]? themes;
    private readonly SimulatedPersonCatalogNode[]? projects;
    /// <summary>Copies fixture ownership; simple identity searches need links but not person attribute rows.</summary>
    internal SimulatedPersonSearch(IEnumerable<(int DocumentId, int PersonId)> links, IEnumerable<SimulatedSearchPerson> people,
        IEnumerable<SimulatedPersonCatalogNode>? themes, IEnumerable<SimulatedPersonCatalogNode>? projects)
    {
        documentPeople = links.GroupBy(x => x.DocumentId).ToDictionary(x => x.Key, x => x.Select(row => row.PersonId).Distinct().ToArray());
        this.people = people.Select(person => person with { OrganizationForms = person.OrganizationForms.ToArray(),
            ResponsibleEmployees = person.ResponsibleEmployees.ToArray(), Themes = person.Themes.ToArray() }).ToDictionary(x => x.Id);
        this.themes = themes?.ToArray(); this.projects = projects?.ToArray();
    }
    /// <summary>Returns a document predicate borrowing only store-owned snapshots; it creates no live subscriptions.</summary>
    internal Func<int, bool> Compile(PersonSearchCriterion criterion)
    {
        if (criterion.Attributes is null)
            return id => criterion.RequireAll ? criterion.Ids.All(person => (documentPeople.GetValueOrDefault(id) ?? []).Contains(person))
                : criterion.Ids.Any(person => (documentPeople.GetValueOrDefault(id) ?? []).Contains(person));
        var filters = criterion.Attributes;
        static HashSet<int> Expand(IReadOnlyList<int> ids, bool descendants, SimulatedPersonCatalogNode[]? catalog)
        {
            if (!descendants) return ids.ToHashSet();
            if (catalog is null) throw new InvalidOperationException("Missing synthetic person search hierarchy.");
            var roots = catalog.Where(node => ids.Contains(node.Id)).ToArray();
            return catalog.Where(node => roots.Any(root => root.Left <= node.Left && node.Right <= root.Right)).Select(node => node.Id).ToHashSet();
        }
        var selectedThemes = Expand(filters.Themes, filters.ThemeDescendants && filters.Themes.Count != 0, themes);
        var selectedProjects = filters.ProjectId is { } project ? Expand([project], filters.ProjectDescendants, projects) : [];
        bool Match(SimulatedSearchPerson person) =>
            (!(filters.Organization || filters.Physical || filters.Bank) || filters.Organization && person.PersonType == 1 ||
                filters.Physical && person.PersonType == 2 || filters.Bank && person.HasBankCode) &&
            (filters.Checked is null || person.Checked == filters.Checked) &&
            (filters.TerritoryId is null || person.TerritoryId == filters.TerritoryId) &&
            (filters.OrganizationFormId is null || person.OrganizationForms.Contains(filters.OrganizationFormId.Value)) &&
            (filters.ResponsibleEmployees.Count == 0 || person.ResponsibleEmployees.Any(filters.ResponsibleEmployees.Contains)) &&
            (!filters.FilterThemes || (filters.Themes.Count == 0 ? person.Themes.Count == 0 : person.Themes.Any(selectedThemes.Contains))) &&
            (filters.ProjectFilter switch { PersonProjectFilter.Assigned => person.BusinessProjectId.HasValue,
                PersonProjectFilter.Unassigned => person.BusinessProjectId is null,
                PersonProjectFilter.Selected => person.BusinessProjectId is { } id && selectedProjects.Contains(id), _ => true });
        return id => (documentPeople.GetValueOrDefault(id) ?? []).Any(person => people.TryGetValue(person, out var row) && Match(row));
    }
}
