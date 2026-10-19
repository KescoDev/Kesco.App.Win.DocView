namespace DocView.Domain;

/// <summary>Действующее разрешение, наследуемое от явно общей папки-предка, а не разрешение содержимого документа.</summary>
public enum SharedFolderAccess : byte
{
    /// <summary>Разрешает только разрешённый просмотр документов.</summary>
    ReadOnly = 0,
    /// <summary>Также разрешает менять принадлежность этой общей папке без управления остальной работой владельца.</summary>
    FullAccess = 1
}

/// <summary>Фактические владелец и некорневая папка, зафиксированные общей навигацией; не подмена личности владельца.</summary>
public sealed record SharedFolderKey
{
    /// <summary>Владелец, записанный в существующих строках папок и работы.</summary>
    public int OwnerId { get; }
    /// <summary>Некорневой идентификатор папки БД.</summary>
    public int FolderId { get; }
    /// <summary>Отклоняет корни и неверные идентификаторы до вызова адаптера.</summary>
    public SharedFolderKey(int ownerId, int folderId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ownerId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId); OwnerId = ownerId; FolderId = folderId; }
    /// <summary>Логический идентификатор принадлежности для квитанций фиксации, а не разрешение доступа.</summary>
    public WorkFolderKey Membership => new(OwnerId, FolderId);
}

/// <summary>Одна уникальная видимая общая папка; ParentId равен null, если реальный родитель не является общим.</summary>
public sealed record SharedFolder(SharedFolderKey Key, int? ParentId, string Name, string OwnerName, int SortOrder, SharedFolderAccess Access);

/// <summary>Явный общий источник для просмотра, сообщений и поиска; адаптеры перепроверяют текущее разрешение, принадлежность и права документа.</summary>
public sealed record SharedDocumentContext(SharedFolderKey Folder) : DocumentReadContext;

/// <summary>Прямое разрешение с полной серверной версией аудита только для управления фактическим владельцем.</summary>
public sealed record SharedFolderGrant(int Id, WorkFolderKey Folder, int RecipientId, string RecipientName,
    SharedFolderAccess Access, int ModifiedBy, DateTime ModifiedUtc);

/// <summary>Одно намерение непосредственного разрешения; null в доступе удаляет зафиксированное исходное разрешение, null в оригинале создаёт новое.</summary>
public sealed record SharedGrantEdit(int RecipientId, SharedFolderAccess? Access, SharedFolderGrant? Original);

/// <summary>Подтверждённый полный результат последовательности разрешений; ошибки после отправки содержат отдельные частичные подтверждения.</summary>
public enum SharedGrantOutcome
{
    /// <summary>Запрошенные изменения зафиксированы.</summary>
    Completed,
    /// <summary>Все запрошенные значения уже совпадали.</summary>
    Unchanged,
    /// <summary>Исходные зафиксированные значения перестали совпадать; запись не выполнялась.</summary>
    Stale,
    /// <summary>У нового получателя уже есть прямое разрешение; до правки требуется обновление.</summary>
    Duplicate,
    /// <summary>Владелец, папка или получатель сейчас недоступны.</summary>
    Unavailable
}

/// <summary>Снимок прямых разрешений после триггеров для подтверждённого управления владельцем; удалённые строки отсутствуют.</summary>
public sealed record SharedGrantReceipt(SharedGrantOutcome Outcome, IReadOnlyList<SharedFolderGrant> Grants);
