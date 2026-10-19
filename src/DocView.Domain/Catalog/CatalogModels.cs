using System.Globalization;

namespace DocView.Domain;

/// <summary>Распознаваемая группировка архива, независимая от личности оператора и владения рабочей папкой.</summary>
public enum CatalogGrouping
{
    /// <summary>Несгруппированный корень архива.</summary>
    None,
    /// <summary>Лицо, затем иерархия типов.</summary>
    PersonType,
    /// <summary>Иерархия типов, затем лицо.</summary>
    TypePerson,
    /// <summary>Только лицо.</summary>
    Person,
    /// <summary>Только иерархия типов.</summary>
    Type
}
/// <summary>Смысл прежнего сегмента каталога; нулевое лицо означает отсутствие связей либо связь только с текущей организацией.</summary>
public enum CatalogAxis
{
    /// <summary>Контрагент либо нулевое лицо со смыслом, зависящим от контекста.</summary>
    Person,
    /// <summary>Тип документа, заменяемый при спуске по иерархии.</summary>
    Type
}
/// <summary>Проверенный компонент пути; не предоставляет видимость и разрешение.</summary>
public sealed record CatalogSegment(CatalogAxis Axis, int Id);

/// <summary>Строгий кодек прежнего пути каталога для навигации, хранения и подтверждения общего доступа.</summary>
/// <remarks>At most one L and one T, varchar(50) compatible. A type child replaces T;
/// it does not append another T. Malformed/unknown paths never silently become root.</remarks>
public sealed record CatalogPath
{
    /// <summary>Исходный канонический контракт ASCII для операций совместимого с прежней реализацией поставщика.</summary>
    public string Value { get; }
    /// <summary>Неизменные компоненты группировки без признака корня.</summary>
    public IReadOnlyList<CatalogSegment> Segments { get; }
    /// <summary>Корневой архивный контекст, а не рабочая папка.</summary>
    public static CatalogPath Root { get; } = Parse("|");
    /// <summary>Необязательное выбранное лицо; ноль означает внутреннее лицо или его отсутствие в зависимости от контекста.</summary>
    public int? PersonId => Segments.FirstOrDefault(x => x.Axis == CatalogAxis.Person)?.Id;
    /// <summary>Выбранный тип на текущем уровне вложенного множества.</summary>
    public int? TypeId => Segments.FirstOrDefault(x => x.Axis == CatalogAxis.Type)?.Id;
    /// <summary>Компоненты группировки, уже использованные этим путём.</summary>
    public string Order => string.Concat(Segments.Select(x => x.Axis == CatalogAxis.Person ? "L" : "T"));
    private CatalogPath(string value, CatalogSegment[] segments) { Value = value; Segments = Array.AsReadOnly(segments); }
    /// <summary>Отклоняет неподдерживаемые виды, повторные оси, чрезмерные значения и нечисловые идентификаторы до вызовов адаптера.</summary>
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
    /// <summary>Добавляет следующую группировку либо заменяет существующий компонент типа вложенным типом.</summary>
    public CatalogPath With(CatalogAxis axis, int id)
    {
        if (!Enum.IsDefined(axis) || id < 0 || axis == CatalogAxis.Type && id == 0) throw new ArgumentOutOfRangeException(nameof(id));
        var parts = Segments.ToList(); int index = parts.FindIndex(x => x.Axis == axis);
        if (index >= 0) parts[index] = new(axis, id); else parts.Add(new(axis, id));
        return Parse("|" + string.Concat(parts.Select(x => $"\\{(x.Axis == CatalogAxis.Person ? 'L' : 'T')}:{x.Id}")));
    }
    /// <inheritdoc />
    public override string ToString() => Value;
    /// <summary>Каноническая идентичность пути, независимая от созданного набора сегментов.</summary>
    public bool Equals(CatalogPath? other) => other?.Value == Value;
    /// <inheritdoc />
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Value);
}

/// <summary>Только настройки каталога; остальные настройки должны сохраняться при записи каталога без изменений.</summary>
/// <remarks>Null organization requires an explicit all-organizations permission. Date codes retain
/// the database Filter2Date contract (zero disables; 1..6 select calendar periods).</remarks>
public sealed record CatalogPreferences
{
    /// <summary>Текущая организация архива, отдельная от лица пути и выполняющего сотрудника.</summary>
    public int? CurrentOrganizationId { get; }
    /// <summary>Первая и вторая группировки каталога; None отображает несгруппированный корень.</summary>
    public CatalogGrouping Grouping { get; }
    /// <summary>Включать вложенные типы и документы промежуточной группировки.</summary>
    public bool IncludeSublevels { get; }
    /// <summary>Прежний календарный период даты документа.</summary>
    public int DocumentDateFilter { get; }
    /// <summary>Прежний календарный период архивирования изображения.</summary>
    public int ArchiveDateFilter { get; }
    /// <summary>Прежняя сериализованная группировка, общая для проверки пути и сопоставления поставщика.</summary>
    public string Order => Grouping switch { CatalogGrouping.PersonType => "LT", CatalogGrouping.TypePerson => "TL", CatalogGrouping.Person => "L", CatalogGrouping.Type => "T", _ => "" };
    /// <summary>Фиксирует неизменные проверенные настройки без часов и соединения БД.</summary>
    public CatalogPreferences(int? currentOrganizationId, CatalogGrouping grouping = CatalogGrouping.PersonType,
        bool includeSublevels = false, int documentDateFilter = 0, int archiveDateFilter = 0)
    {
        if (currentOrganizationId is <= 0 || !Enum.IsDefined(grouping) || documentDateFilter is < 0 or > 6 || archiveDateFilter is < 0 or > 6)
            throw new ArgumentOutOfRangeException(nameof(currentOrganizationId));
        CurrentOrganizationId = currentOrganizationId; Grouping = grouping; IncludeSublevels = includeSublevels;
        DocumentDateFilter = documentDateFilter; ArchiveDateFilter = archiveDateFilter;
    }
    /// <summary>Проверяет совместимость группировки независимо от существования соответствующей записи каталога.</summary>
    public bool Accepts(CatalogPath path) => Order.StartsWith(path.Order, StringComparison.Ordinal);
    /// <summary>Управляет допустимостью списка с сохранением правил показа только листьев либо потомков.</summary>
    public bool ShowsDocuments(CatalogPath path) => Accepts(path) && (IncludeSublevels || path.Order == Order);
    /// <summary>Строго преобразует сохранённую группировку без скрытой замены повреждённых настроек.</summary>
    public static CatalogGrouping ParseGrouping(string value) => value switch
    { "LT" => CatalogGrouping.PersonType, "TL" => CatalogGrouping.TypePerson, "L" => CatalogGrouping.Person, "T" => CatalogGrouping.Type, "" => CatalogGrouping.None, _ => throw new ArgumentException("Unsupported catalog grouping.") };
}

/// <summary>Роли видимых узлов каталога; устаревшие элементы WinForms в контракт не входят.</summary>
public enum CatalogNodeKind
{
    /// <summary>Именованный тип документа.</summary>
    Type,
    /// <summary>Безымянная группировка, представленная синонимами типа.</summary>
    SynonymGroup,
    /// <summary>Юридическое лицо, связанное с разрешённым документом.</summary>
    Organization,
    /// <summary>Физическое лицо, связанное с разрешённым документом.</summary>
    Person,
    /// <summary>Нет связанного лица в контексте всех организаций.</summary>
    NoPerson,
    /// <summary>Связана только текущая организация.</summary>
    Internal
}
/// <summary>Один разрешённый элемент каталога с отложенным раскрытием; замена пути типа отличается от добавления компонента группировки.</summary>
public sealed record CatalogNode(CatalogPath Path, string Caption, CatalogNodeKind Kind, bool HasChildren);
/// <summary>Ограниченная упорядоченная страница потомков с явным признаком продолжения.</summary>
public sealed record CatalogNodePage(IReadOnlyList<CatalogNode> Items, bool HasMore);
/// <summary>Разрешённая строка каталога с прежними наблюдениями прочтения и бухгалтерии без предположения о принадлежности рабочему списку.</summary>
public sealed record CatalogDocument(int DocumentId, int TypeId, string TypeName, string Title, string Number, DateTime? DocumentDate,
    string Description, bool IsRead, int? MainImageId, string AccountingMarks);
/// <summary>Страница документов не содержит весь архив ради отрисовки первой видимой области.</summary>
public sealed record CatalogDocumentPage(IReadOnlyList<CatalogDocument> Items, bool HasMore)
{
    /// <summary>Достигнут исходный серверный предел отображения; визуальные страницы охватывают только возвращённый набор.</summary>
    public bool ReachedOriginalLimit { get; init; }
}
/// <summary>Зарегистрированный оператор и существующие настройки; отсутствие настроек требует явной операции инициализации.</summary>
public sealed record CatalogSession(int EmployeeId, CatalogPreferences? Preferences)
{
    /// <summary>Разрешённое название существующей текущей организации; отсутствие не выбирает организацию-замену.</summary>
    public string? CurrentOrganizationCaption { get; init; }
}
/// <summary>Определённый допустимый контекст или явная причина ошибки; отсутствие не расширяет полномочия.</summary>
public sealed record CatalogResolution(CatalogPath? Path, string? Reason, IReadOnlyList<CatalogPath>? Route = null)
{
    /// <summary>Независимо наблюдаемый сеанс после исходного серверного изменения фильтра; не клиентская запись настроек.</summary>
    public CatalogSession? ReconciledSession { get; init; }
}

/// <summary>Каталоги диалогов поиска и свойств; каждый поставщик предоставляет свой разрешённый источник.</summary>
public enum LookupKind
{
    /// <summary>Организации, доступные для архивных настроек текущего оператора.</summary>
    CurrentOrganization,
    /// <summary>Типы документов, включая выбор иерархии и синонимов.</summary>
    DocumentType,
    /// <summary>Разрешённые юридические и физические лица.</summary>
    Person,
    /// <summary>Текущий справочник сотрудников, доступных для выбора.</summary>
    Employee,
    /// <summary>Зарегистрированный каталог хранения изображений.</summary>
    Storage,
    /// <summary>Идентификаторы печатных форм и исходные названия.</summary>
    PrintedForm,
    /// <summary>Идентификаторы действующих штампов; выбор не даёт права установки.</summary>
    Stamp,
    /// <summary>Справочник территорий лиц.</summary>
    Territory,
    /// <summary>Организационно-правовые формы.</summary>
    OrganizationForm,
    /// <summary>Вложенные темы лиц.</summary>
    PersonTheme,
    /// <summary>Иерархия открытых деловых проектов.</summary>
    BusinessProject,
    /// <summary>Типы финансовых операций.</summary>
    FinancialType,
    /// <summary>Бухгалтерские идентификаторы; отсутствующие внешние названия остаются явными идентификаторами.</summary>
    Accounting
}
/// <summary>Один постоянный идентификатор каталога; ноль допустим только для явно разрешённого элемента всех организаций.</summary>
public sealed record LookupEntry(int Id, string Caption);
/// <summary>Ограниченный результат поиска, способный сохранять отсутствующие выбранные идентификаторы вне текущей страницы.</summary>
public sealed record LookupPage(IReadOnlyList<LookupEntry> Items, bool HasMore);
/// <summary>Независимый результат изменения настроек или общего доступа; после неизвестных ошибок требуется сверка чтением.</summary>
public enum CatalogWriteOutcome
{
    /// <summary>Подтверждённая операция настроек или разрешений; не обещание общей клиентской транзакции.</summary>
    Completed,
    /// <summary>Зафиксированные настройки больше не совпадают с достоверным состоянием.</summary>
    ContextChanged,
    /// <summary>У пользователя нет единственного зарегистрированного сотрудника.</summary>
    NoOperator,
    /// <summary>Выбранная организация или контекст всех организаций недоступны.</summary>
    OrganizationDenied,
    /// <summary>Подтверждённый получатель больше не существует.</summary>
    RecipientMissing,
    /// <summary>Выбранный тип или лицо исчезли.</summary>
    PathMissing
}
/// <summary>Подтверждённая запись с количеством; общий доступ не меняет владение и рабочие размещения.</summary>
public sealed record CatalogWriteReceipt(CatalogWriteOutcome Outcome, int ChangedCount = 0);
/// <summary>Точное подтверждённое намерение общего доступа; исходная серверная операция управляет выбором и разрешениями после неатомарной предварительной проверки.</summary>
public sealed record CatalogShareRequest(CatalogPath Path, CatalogPreferences Preferences, int RecipientId);
/// <summary>Разрешённое направление связанных документов для навигации DocumentNode.</summary>
public enum CatalogLinkDirection
{
    /// <summary>Документы, от которых происходит выбранный документ.</summary>
    Bases,
    /// <summary>Документы, происходящие от выбранного документа.</summary>
    Results,
    /// <summary>Корень закреплённого документа перечисляет объединение непосредственных оснований и результатов.</summary>
    Both
}
