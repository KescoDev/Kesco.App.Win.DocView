using DocView.Domain;

namespace DocView.Application;

/// <summary>Смысл уведомления об устаревании данных БД; его получение не разрешает изменение БД.</summary>
public enum DatabaseNotificationKind
{
    /// <summary>Повторно запросить рабочие списки и счётчики после отправки.</summary>
    WorkRefresh,
    /// <summary>Документ получил сообщение; повторно запросить сообщения и рабочее состояние.</summary>
    NewMessage,
    /// <summary>Изменилось прочтение; текущее значение БД имеет приоритет над пакетами, пришедшими не по порядку.</summary>
    ReadState,
    /// <summary>Изменилось размещение в рабочем списке; арифметические поправки счётчиков не применяются.</summary>
    WorkPlacement,
    /// <summary>Перезагрузить разрешённую структуру папок.</summary>
    FolderStructure,
    /// <summary>Компоненты выбранного документа могли устареть.</summary>
    Document,
    /// <summary>Папка факсов изменилась; уведомление обрабатывает адаптер факсов.</summary>
    Fax
}

/// <summary>Независимое от транспорта уведомление об устаревании, выданное прежним декодером UDP.</summary>
/// <remarks>
/// IDs are hints, not trusted row data. Consumers recheck access through Application services.
/// FolderId may be zero (root) or -1 (no folder in read-state messages). Action preserves the
/// legacy marker for downstream routing; Read is optional. No message body is retained.
/// </remarks>
public sealed record DatabaseNotification(DatabaseNotificationKind Kind, int EmployeeId = 0,
    int FolderId = 0, int DocumentId = 0, string Action = "", bool? Read = null)
{
    /// <summary>Локальное подтверждённое устаревание подписи; уведомления UDP о документе по умолчанию затрагивают документ целиком.</summary>
    public DocumentSignatureScope? SignatureOverlay { get; init; }
}

/// <summary>Ограниченный набор уведомлений об устаревании для одного обновления по достоверным данным.</summary>
/// <remarks>RequiresReconciliation means hints were lost, explicitly invalidated or a previous refresh failed.
/// It must cause an authorized full refresh, never replay of missing database writes.</remarks>
public sealed record NotificationBatch(IReadOnlyList<DatabaseNotification> Notifications, bool RequiresReconciliation);
