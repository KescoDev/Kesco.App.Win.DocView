namespace DocView.Domain;

/// <summary>Замкнутый набор независимых от БД условий документа; запрос объединяет условия через AND.</summary>
public abstract class DocumentCriterion
{
    private protected DocumentCriterion() { }
}

/// <summary>Совпадает с любым идентификатором списка либо со всеми при прежнем режиме AND; различные идентификаторы тогда не дают совпадения.</summary>
public sealed class DocumentIdsCriterion : DocumentCriterion
{
    /// <summary>Неизменные положительные различные идентификаторы документов.</summary>
    public IReadOnlyList<int> Ids { get; }
    /// <summary>Прежнее объединение списка; различные идентификаторы не переосмысливаются как OR.</summary>
    public bool RequireAll { get; }
    /// <summary>Фиксирует ограниченные идентификаторы до отправки поиска.</summary>
    public DocumentIdsCriterion(IReadOnlyList<int> ids, bool requireAll = false)
    {
        Ids = new FoundIdSearch(ids, FoundSearchMode.Replace).DocumentIds;
        RequireAll = requireAll;
    }
}

/// <summary>Условие даты документа с включительной нижней и исключительной верхней границами дня либо поиском отсутствующей даты.</summary>
/// <remarks>Bounds are local calendar values without timezone conversion. Reversed intervals match nothing,
/// as in legacy DateOption; null dates match only the explicit missing-date predicate.</remarks>
public sealed class DocumentDateCriterion : DocumentCriterion
{
    /// <summary>Включительная нижняя граница в полночь; null означает отсутствие нижней границы.</summary>
    public DateTime? From { get; }
    /// <summary>Исключительная верхняя граница в полночь; null означает отсутствие верхней границы.</summary>
    public DateTime? Until { get; }
    /// <summary>При отсутствии обеих границ совпадают только документы без даты.</summary>
    public bool Missing => From is null && Until is null;
    /// <summary>Фиксирует календарные границы, не принимая время, отличное от полуночи.</summary>
    public DocumentDateCriterion(DateTime? from, DateTime? until)
    {
        if (from?.TimeOfDay > TimeSpan.Zero || until?.TimeOfDay > TimeSpan.Zero)
            throw new ArgumentException("Expected calendar-day boundaries.");
        From = from.HasValue ? DateTime.SpecifyKind(from.Value, DateTimeKind.Unspecified) : null;
        Until = until.HasValue ? DateTime.SpecifyKind(until.Value, DateTimeKind.Unspecified) : null;
    }
}

/// <summary>Документ должен иметь разрешённую рабочую принадлежность для явно заданного сотрудника или текущего оператора.</summary>
/// <remarks>DIV-009 gives old and current XML names the same employee semantics. This predicate never grants
/// work/document access; providers retain their existing authorization and resolve null to the executing operator.</remarks>
public sealed class DocumentWorkCriterion : DocumentCriterion
{
    /// <summary>Явный положительный идентификатор сотрудника либо null для текущего выполняющего оператора.</summary>
    public int? EmployeeId { get; }
    /// <summary>Отклоняет неверные идентификаторы вместо скрытого расширения поиска на другого сотрудника.</summary>
    public DocumentWorkCriterion(int? employeeId = null)
    {
        if (employeeId is <= 0) throw new ArgumentOutOfRangeException(nameof(employeeId));
        EmployeeId = employeeId;
    }
}

/// <summary>Зафиксированный запрос AND для найденного текущего пользователя; без XML, SQL и объектов интерфейса.</summary>
public sealed class FoundCriteriaSearch
{
    /// <summary>Неизменные упорядоченные условия. Пустой набор означает явно подтверждённый неограниченный запрос.</summary>
    public IReadOnlyList<DocumentCriterion> Criteria { get; }
    /// <summary>Атомарная операция над найденным текущего пользователя.</summary>
    public FoundSearchMode Mode { get; }
    /// <summary>Ограничивает сложность запроса и требует явного согласия для запроса без условий.</summary>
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
