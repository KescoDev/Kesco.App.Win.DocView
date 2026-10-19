namespace DocView.Domain;

/// <summary>Необязательное условие делового проекта связанного контрагента.</summary>
public enum PersonProjectFilter
{
    /// <summary>Без ограничения делового проекта.</summary>
    None,
    /// <summary>Любой зарегистрированный деловой проект, отличный от null.</summary>
    Assigned,
    /// <summary>Без зарегистрированного делового проекта.</summary>
    Unassigned,
    /// <summary>Явный проект либо его потомки с самим проектом.</summary>
    Selected
}

/// <summary>Все фильтры атрибутов применяются к одному разрешённому связанному лицу, а не разным контрагентам.</summary>
/// <remarks>Used only in the advanced ЛицаКонтрагенты search mode. Organization/physical/bank selections
/// combine with OR; the remaining selected attributes combine with AND. No display names or SQL are stored.</remarks>
public sealed class PersonAttributeFilters
{
    /// <summary>Принимать организации, прежний тип лица 1.</summary>
    public bool Organization { get; }
    /// <summary>Принимать физических лиц, прежний тип лица 2.</summary>
    public bool Physical { get; }
    /// <summary>Принимать лиц с непустым банковским идентификатором.</summary>
    public bool Bank { get; }
    /// <summary>Бухгалтерская проверка; null означает любое состояние, включая прежнее одновременное включение обоих признаков.</summary>
    public bool? Checked { get; }
    /// <summary>Необязательная явная территория регистрации.</summary>
    public int? TerritoryId { get; }
    /// <summary>Необязательная явная организационно-правовая форма.</summary>
    public int? OrganizationFormId { get; }
    /// <summary>Подходит любой выбранный ответственный сотрудник.</summary>
    public IReadOnlyList<int> ResponsibleEmployees { get; }
    /// <summary>True применяет условие темы; пустой список означает отсутствие всех типов лиц, не являющихся сотрудниками.</summary>
    public bool FilterThemes { get; }
    /// <summary>Объединённые явные выбранные темы лиц.</summary>
    public IReadOnlyList<int> Themes { get; }
    /// <summary>Включить каждую тему и её потомков.</summary>
    public bool ThemeDescendants { get; }
    /// <summary>Выбранное условие делового проекта.</summary>
    public PersonProjectFilter ProjectFilter { get; }
    /// <summary>Явный выбранный проект, присутствующий только для Selected.</summary>
    public int? ProjectId { get; }
    /// <summary>Включить выбранный проект и его потомков.</summary>
    public bool ProjectDescendants { get; }

    /// <summary>Фиксирует ограниченные неизменные фильтры и отклоняет условие, которое иначе незаметно исчезло бы.</summary>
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

/// <summary>Поиск контрагента по связанным идентификаторам либо группе атрибутов одного связанного лица.</summary>
public sealed class PersonSearchCriterion : DocumentCriterion
{
    /// <summary>Явные идентификаторы связанных лиц для простого режима.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Простой режим требует каждое выбранное лицо, допуская разные строки связей.</summary>
    public bool RequireAll { get; }
    /// <summary>Расширенные атрибуты одного лица либо null для простого режима идентификаторов.</summary>
    public PersonAttributeFilters? Attributes { get; }
    /// <summary>Фиксирует непустое простое условие идентификаторов.</summary>
    public PersonSearchCriterion(IReadOnlyList<int> ids, bool requireAll = false)
    { Ids = new DocumentIdsCriterion(ids).Ids; RequireAll = requireAll; }
    /// <summary>Фиксирует расширенное условие; прежние идентификаторы значений намеренно не используются в этом режиме.</summary>
    public PersonSearchCriterion(PersonAttributeFilters attributes)
    { ArgumentNullException.ThrowIfNull(attributes); Attributes = attributes; Ids = Array.Empty<int>(); }
}
