namespace DocView.Domain;

/// <summary>Подтверждение внешнего принятия; Accepted не означает доставку человеку и физическую печать.</summary>
public enum DeliveryState
{
    /// <summary>Известное отсутствие внешней отправки.</summary>
    NotStarted,
    /// <summary>Сервер или адаптер вернул связанную квитанцию принятия.</summary>
    Accepted,
    /// <summary>Отправленное намерение могло иметь последствия; требуется сверка статуса.</summary>
    Unknown
}

/// <summary>Замкнутая диагностика, общая для почты, печати и факсов; исключает содержимое и сообщения зависимостей.</summary>
public enum DeliveryIssue
{
    /// <summary>Категории ошибки нет.</summary>
    None,
    /// <summary>Неверные или противоречивые зафиксированные данные.</summary>
    Invalid,
    /// <summary>Отказано в текущем отдельном праве способа передачи или оператора.</summary>
    Denied,
    /// <summary>Зафиксированная версия источника больше не актуальна.</summary>
    SourceChanged,
    /// <summary>Зависимость или установленная возможность недоступны.</summary>
    Unavailable,
    /// <summary>Другой владелец активен либо входящий файл ещё записывается.</summary>
    Busy,
    /// <summary>Ограниченный резерв метаданных или ресурсов исчерпан.</summary>
    Capacity,
    /// <summary>Отмена до подтверждённого внешнего действия.</summary>
    Cancelled,
    /// <summary>Конечный срок операции истёк до подтверждённого действия.</summary>
    TimedOut,
    /// <summary>Подготовка всех источников не завершилась.</summary>
    PreparationFailed,
    /// <summary>Обязательный барьер аудита или отправки не установлен.</summary>
    AuditFailed,
    /// <summary>Нет связанного подтверждения результата отправленного намерения.</summary>
    Unconfirmed,
    /// <summary>Квитанция действительна, но собственный ресурс ещё требует явного освобождения.</summary>
    CleanupFailed,
    /// <summary>Этот идентификатор не допускает новое внешнее действие.</summary>
    AlreadyAttempted
}

/// <summary>Один связанный внешний результат; RemoteId — закрытые предметные данные, а не диагностический текст.</summary>
public sealed record DeliveryReceipt(Guid IntentId, DeliveryState State, DeliveryIssue Issue, string? RemoteId = null)
{
    /// <summary>Исключает закрытые внешние идентификаторы из случайного форматирования.</summary>
    public override string ToString() => nameof(DeliveryReceipt);
    /// <summary>Проверяет ответ адаптера до утверждения о принятии; при неверных данных неизвестность сохраняется.</summary>
    public bool IsValidFor(Guid id) => IntentId == id && Enum.IsDefined(State) && Enum.IsDefined(Issue) &&
        (RemoteId is null || RemoteId.Length is > 0 and <= 2048) &&
        (State != DeliveryState.Accepted || Issue is DeliveryIssue.None or DeliveryIssue.CleanupFailed && !string.IsNullOrWhiteSpace(RemoteId)) &&
        (State != DeliveryState.Unknown || Issue is DeliveryIssue.Unconfirmed or DeliveryIssue.CleanupFailed) &&
        (State != DeliveryState.NotStarted || RemoteId is null && Issue is not (DeliveryIssue.None or DeliveryIssue.Unconfirmed));
}
