using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Построение условий SQL 2008 R2 для разрешённых связей контрагентов документа и расширенных фильтров одного лица.</summary>
/// <remarks>Invoked inside the atomic found-set transaction. Provider-only cross-database identifiers
/// preserve PostgreSQL replaceability. Values use bounded XML/scalar parameters; person names are never queried/logged.</remarks>
internal static class PersonSearchSql
{
    /// <summary>Создаёт полное условие с сохранением объединения простого списка и группировки расширенных атрибутов.</summary>
    internal static string Compile(PersonSearchCriterion criterion, string key, Dictionary<string, object?> parameters)
    {
        string Ids(IReadOnlyList<int> ids, string suffix)
        {
            parameters[key + suffix] = new XElement("ids", ids.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
            return $$"""
                SELECT p.n.value ('.', 'int')
                FROM (
                    SELECT CONVERT (xml, @{{key}}{{suffix}}) AS ids) a CROSS APPLY a.ids.nodes ('/ids/id') p (n)
                """;
        }
        if (criterion.Attributes is null)
        {
            string people = Ids(criterion.Ids, "People");
            return criterion.RequireAll
                ? $"NOT EXISTS(SELECT 1 FROM ({people}) selected(Id) WHERE NOT EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов link WHERE link.КодДокумента=d.КодДокумента AND link.КодЛица=selected.Id))"
                : $"EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов link WHERE link.КодДокумента=d.КодДокумента AND link.КодЛица IN({people}))";
        }
        var filters = criterion.Attributes;
        var terms = new List<string>(); var kinds = new List<string>();
        if (filters.Organization) kinds.Add("person.ТипЛица=1");
        if (filters.Physical) kinds.Add("person.ТипЛица=2");
        if (filters.Bank) kinds.Add("(person.БИК<>N'' OR person.SWIFT<>N'')");
        if (kinds.Count > 0) terms.Add("(" + string.Join(" OR ", kinds) + ")");
        if (filters.Checked is { } verified) { parameters[key + "Checked"] = verified; terms.Add($"person.Проверено=@{key}Checked"); }
        if (filters.TerritoryId is { } territory) { parameters[key + "Territory"] = territory; terms.Add($"person.КодТерритории=@{key}Territory"); }
        if (filters.OrganizationFormId is { } organization)
        {
            parameters[key + "Organization"] = organization;
            terms.Add($"(EXISTS(SELECT 1 FROM Справочники.dbo.vwКарточкиФизЛиц card JOIN Справочники.dbo.ОргПравФормы form ON form.КодОргПравФормы=card.КодОргПравФормы WHERE card.КодЛица=person.КодЛица AND form.КодОргПравФормы=@{key}Organization) OR EXISTS(SELECT 1 FROM Справочники.dbo.vwКарточкиЮрЛиц card JOIN Справочники.dbo.ОргПравФормы form ON form.КодОргПравФормы=card.КодОргПравФормы WHERE card.КодЛица=person.КодЛица AND form.КодОргПравФормы=@{key}Organization))");
        }
        if (filters.ResponsibleEmployees.Count > 0)
            terms.Add($"EXISTS(SELECT 1 FROM Справочники.dbo.vwЛица_Сотрудники responsible WHERE responsible.КодЛица=person.КодЛица AND responsible.КодСотрудника IN({Ids(filters.ResponsibleEmployees, "Responsible")}))");
        if (filters.FilterThemes)
        {
            string theme = "";
            if (filters.Themes.Count > 0)
            {
                string ids = Ids(filters.Themes, "Themes");
                if (filters.ThemeDescendants) ids = $$"""
                    SELECT child.КодТемыЛица
                    FROM Справочники.dbo.vwТемыЛиц child
                    JOIN Справочники.dbo.vwТемыЛиц parent ON child.L >= parent.L
                    AND child.R <= parent.R
                    WHERE parent.КодТемыЛица IN ({{ids}})
                    """;
                theme = $" AND type.КодТемыЛица IN({ids})";
            }
            terms.Add($"{(filters.Themes.Count == 0 ? "NOT " : "")}EXISTS(SELECT 1 FROM Справочники.dbo.Лица_ТипыЛиц assignment JOIN Справочники.dbo.ТипыЛиц type ON type.КодТипаЛица=assignment.КодТипаЛица WHERE assignment.КодЛица=person.КодЛица AND assignment.Сотрудник=0{theme})");
        }
        if (filters.ProjectFilter == PersonProjectFilter.Assigned) terms.Add("person.КодБизнесПроекта IS NOT NULL");
        if (filters.ProjectFilter == PersonProjectFilter.Unassigned) terms.Add("person.КодБизнесПроекта IS NULL");
        if (filters.ProjectId is { } project)
        {
            parameters[key + "Project"] = project;
            terms.Add(filters.ProjectDescendants
                ? $"person.КодБизнесПроекта IN(SELECT child.КодБизнесПроекта FROM Справочники.dbo.БизнесПроекты child JOIN Справочники.dbo.БизнесПроекты parent ON child.L>=parent.L AND child.R<=parent.R WHERE parent.КодБизнесПроекта=@{key}Project)"
                : $"person.КодБизнесПроекта=@{key}Project");
        }
        return $"EXISTS(SELECT 1 FROM dbo.vwЛицаДокументов link JOIN Справочники.dbo.vwЛица person ON person.КодЛица=link.КодЛица WHERE link.КодДокумента=d.КодДокумента AND {string.Join(" AND ", terms)})";
    }
}
