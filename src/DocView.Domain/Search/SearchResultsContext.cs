namespace DocView.Domain;

/// <summary>Источник основной таблицы результатов поиска только для чтения с явными владельцем и областью отображения бухгалтерии.</summary>
/// <remarks>The owner is not an authorization grant. Providers recheck their original authorized views.
/// Organization affects accounting marks only; it must not become an implicit filter on search results.</remarks>
public abstract record SearchResultsContext : DocumentReadContext
{
    /// <summary>Владелец корня найденного или узла сохранённого запроса; отметки прочтения относятся к этому сотруднику.</summary>
    public int EmployeeId { get; }
    /// <summary>Необязательная организация отображаемых бухгалтерских отметок, независимая от принадлежности результату.</summary>
    public int? OrganizationId { get; }
    private protected SearchResultsContext(int employeeId, int? organizationId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        if (organizationId is <= 0) throw new ArgumentOutOfRangeException(nameof(organizationId));
        EmployeeId = employeeId; OrganizationId = organizationId;
    }
}

/// <summary>Требует принадлежности сохранённому найденному, разрешённому по SID; рабочее размещение не выдумывает.</summary>
public sealed record FoundDocumentContext : SearchResultsContext
{
    /// <summary>Фиксирует выбранный корень; замещаемый сотрудник не обходит ограничение SID исходного представления найденного.</summary>
    public FoundDocumentContext(int employeeId, int? organizationId = null) : base(employeeId, organizationId) { }
}

/// <summary>Проверенный запрос чтения управляемого выбора документа, независимый от сохранённых запросов и сохранённого Found.</summary>
/// <remarks>Used by DocBlock's nested search. EmployeeId must be the actual operator; it is rechecked by providers,
/// not trusted as an access grant. Replace describes the predicate compiler mode and never authorizes a write.</remarks>
public sealed record AdHocQueryDocumentContext : SearchResultsContext
{
    /// <summary>Неизменные условия после проверки XML и явного подтверждения пропусков или неограниченного поиска.</summary>
    public FoundCriteriaSearch Query { get; }
    /// <summary>Фиксирует только запрос чтения; изменения Add и Intersect для этого выбора недопустимы.</summary>
    public AdHocQueryDocumentContext(int employeeId, FoundCriteriaSearch query, int? organizationId = null) : base(employeeId, organizationId)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Mode != FoundSearchMode.Replace) throw new ArgumentException("A document chooser requires a read-only query.", nameof(query));
        Query = query;
    }
}

/// <summary>Просмотр чтением прямой связи из всё ещё разрешённого результата вложенного поиска.</summary>
/// <remarks>DIV-051 separates the preview target from the selected anchor. Providers must check the origin query,
/// source document, current directed relation and target visibility on each read; target need not match the origin
/// predicates. A nested origin is deliberately impossible, bounding the scope to one direct relation.</remarks>
public sealed record SearchLinkedPreviewContext : SearchResultsContext
{
    /// <summary>Проверенный исходный запрос с фактическим идентификатором оператора.</summary>
    public AdHocQueryDocumentContext Origin { get; }
    /// <summary>Выбранный результат, чья текущая принадлежность запросу обязательна.</summary>
    public int SourceDocumentId { get; }
    /// <summary>Через эту область можно читать только данную связанную цель.</summary>
    public int TargetDocumentId { get; }
    /// <summary>Направление выбранной исходной связи; Both и неограниченная связь не принимаются.</summary>
    public CatalogLinkDirection Direction { get; }
    /// <summary>Фиксирует один прямой переход без выдачи доступа и изменения выбранного результата.</summary>
    public SearchLinkedPreviewContext(AdHocQueryDocumentContext origin, int sourceDocumentId, int targetDocumentId, CatalogLinkDirection direction)
        : base((origin ?? throw new ArgumentNullException(nameof(origin))).EmployeeId, origin.OrganizationId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sourceDocumentId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(targetDocumentId);
        if (direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) throw new ArgumentOutOfRangeException(nameof(direction));
        Origin = origin; SourceDocumentId = sourceDocumentId; TargetDocumentId = targetDocumentId; Direction = direction;
    }
}

/// <summary>Выполнение проверенного снимка сохранённого запроса только для чтения, независимо от изменений сохранённого найденного.</summary>
/// <remarks>Legacy FoundNode.LoadDocs/GetQueryDocs reads this query directly. Providers require the query to
/// remain authorized and its original XML unchanged, then evaluate the captured predicates against visible documents.
/// The application, not this model, parses XML and obtains any omission/unrestricted-search confirmation.</remarks>
public sealed record SavedQueryDocumentContext : SearchResultsContext
{
    /// <summary>Исходные идентификатор, имя и XML; XML и пользовательское имя не журналируются.</summary>
    public SavedQuerySnapshot Snapshot { get; }
    /// <summary>Неизменные проверенные условия; Replace является контрактом компилятора и здесь ничего не записывает.</summary>
    public FoundCriteriaSearch Query { get; }
    /// <summary>Отклоняет неверные исходные идентификаторы и чрезмерные снимки до отправки чтения.</summary>
    public SavedQueryDocumentContext(int employeeId, SavedQuerySnapshot snapshot, FoundCriteriaSearch query, int? organizationId = null)
        : base(employeeId, organizationId)
    {
        ArgumentNullException.ThrowIfNull(snapshot); ArgumentNullException.ThrowIfNull(query);
        if (snapshot.Id <= 0 || snapshot.Xml.Length is < 1 or > 262144 || query.Mode != FoundSearchMode.Replace)
            throw new ArgumentException("Invalid saved-query read snapshot.");
        Snapshot = snapshot; Query = query;
    }
}
