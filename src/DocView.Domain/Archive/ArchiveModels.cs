namespace DocView.Domain;

/// <summary>Папка рабочей области сотрудника; null в идентификаторе папки означает корень «В работе» без назначения папки.</summary>
/// <remarks>Employee IDs are database identities, never supplied usernames or authorization grants.</remarks>
public sealed record WorkFolderKey
{
    /// <summary>Владелец, в чьей разрешённой рабочей области находится папка.</summary>
    public int EmployeeId { get; }
    /// <summary>Идентификатор папки либо null для документов, не назначенных папке.</summary>
    public int? FolderId { get; }

    /// <summary>Отклоняет неверные идентификаторы до вызова адаптера. Корень обозначается null, а не нулём.</summary>
    public WorkFolderKey(int employeeId, int? folderId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        if (folderId.HasValue) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId.Value);
        EmployeeId = employeeId;
        FolderId = folderId;
    }
}

/// <summary>Собственная, общая или замещаемая рабочая область сотрудника, разрешённая текущему пользователю. CanManageFolders — возможность интерфейса для собственной личности, а не разрешение записи.</summary>
public sealed record ArchiveEmployee(int Id, string Name, bool CanManageFolders = false);

/// <summary>Видимая рабочая папка в прежнем порядке поля L вложенного множества; владение входит в её идентичность.</summary>
public sealed record WorkFolder(WorkFolderKey Key, int? ParentId, string Name, int SortOrder);

/// <summary>Неизменный снимок навигации архивного поставщика; пустой список сотрудников означает отсутствие зарегистрированной рабочей области.</summary>
public sealed record ArchiveWorkspace(IReadOnlyList<ArchiveEmployee> Employees, IReadOnlyList<WorkFolder> Folders)
{
    /// <summary>Необязательные количества непосредственных документов папки, переданные с навигацией, а не выведенные из одной видимой страницы.</summary>
    public IReadOnlyList<FolderCounter> Counters { get; init; } = [];
}

/// <summary>Видимая строка рабочего списка. Прочтение и бухгалтерские отметки являются наблюдениями, а не предполагаемыми правами.</summary>
/// <remarks>Title fallback, message time and newline formatting are supplied using the legacy query's semantics.</remarks>
public sealed record WorkDocument(int WorkItemId, int DocumentId, string TypeName, string Title,
    string Number, DateTime? DocumentDate, string Description, DateTime? MessageAt,
    bool IsRead, int? MainImageId, string AccountingMarks);

/// <summary>Карточка метаданных документа, всё ещё видимого в запрошенной рабочей папке; не открывает изображение и не отмечает его прочитанным.</summary>
public sealed record DocumentDetails(int DocumentId, string Title, string TypeName, string Number,
    DateTime? DocumentDate, string Description, byte Protection, int? MainImageId, DateTime SavedAt, DateTime ModifiedAt);

/// <summary>Ограниченный запрос списка, чтобы папка не выделяла память под весь свой архив в интерфейсе.</summary>
public sealed record PageRequest
{
    /// <summary>Строки перед текущей страницей в постоянном порядке поставщика.</summary>
    public int Offset { get; }
    /// <summary>Максимальное число видимых строк без дополнительной строки проверки продолжения.</summary>
    public int Size { get; }

    /// <summary>Порядок документов всего списка. Вызовы справочников и дерева оставляют Default.</summary>
    public DocumentSort Sort { get; }

    /// <summary>Создаёт страницу не более 200 строк; расчёт смещения резервирует дополнительную строку проверки продолжения.</summary>
    public PageRequest(int offset = 0, int size = 100, DocumentSort? sort = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (size is < 1 or > 200 || offset > int.MaxValue - size - 1) throw new ArgumentOutOfRangeException(nameof(size));
        Offset = offset;
        Size = size;
        Sort = sort ?? DocumentSort.Default;
    }
}

/// <summary>Одна упорядоченная страница; HasMore определяется дополнительной строкой без дорогого подсчёта всей папки.</summary>
public sealed record DocumentPage(IReadOnlyList<WorkDocument> Items, bool HasMore);
