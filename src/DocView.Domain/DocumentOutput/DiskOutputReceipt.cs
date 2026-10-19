using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Классификация внешних последствий каждого элемента; завершение набора само по себе не доказывает публикацию файла.</summary>
public enum DiskOutputStatus
{
    /// <summary>Готовый файл подтверждён публикатором.</summary>
    Published,
    /// <summary>Попытка не выполнялась, например из-за занятости владельца или неизвестного результата предыдущей фиксации.</summary>
    Skipped,
    /// <summary>Отмена до окончательного действия; подтверждённый файл никогда не относится к этой категории.</summary>
    Cancelled,
    /// <summary>Известный отказ или ошибка без завершённой публикации.</summary>
    Failed,
    /// <summary>Фиксация началась, но последствия не установлены; требуется явная сверка.</summary>
    Unknown
}

/// <summary>Безопасная диагностика из замкнутого набора; пути, сообщения исключений поставщика и имена документов не являются диагностикой.</summary>
public enum DiskOutputIssue
{
    /// <summary>Диагностика отсутствует.</summary>
    None,
    /// <summary>Операция уже владеет набором; очередь и повторное одновременное освобождение не создаются.</summary>
    Busy,
    /// <summary>Предыдущее заимствование не удалось освободить; требуется явное восстановление очистки.</summary>
    CleanupRequired,
    /// <summary>Владелец закрыт и не может начать новую публикацию.</summary>
    OwnerClosed,
    /// <summary>Превышен явный предел регистраций, заимствований, байтов, заданий или резервирований проверки адаптера.</summary>
    CapacityExceeded,
    /// <summary>Точное логическое имя не поддерживается платформой назначения; скрытое исправление не выполнялось.</summary>
    UnsupportedName,
    /// <summary>Предыдущая неопределённая фиксация или нарушенный контракт публикатора остановили последующие элементы.</summary>
    NotAttempted,
    /// <summary>Артефакт неполон либо связан с другим неизменным запросом или элементом.</summary>
    InvalidPreparation,
    /// <summary>Допуск архива или подготовка отметки существующим владельцем аудита не подтверждены.</summary>
    AuditAdmissionMissing,
    /// <summary>Текущий источник или версия редактирования больше не совпадают с зафиксированными данными.</summary>
    SourceChanged,
    /// <summary>Точные текущие наблюдения не получены.</summary>
    FactsUnavailable,
    /// <summary>Текущее разрешение Download отклонено.</summary>
    RightsDenied,
    /// <summary>Адаптер не может обработать точно запрошенный вывод.</summary>
    UnsupportedCapability,
    /// <summary>Регистрация назначения недоступна или неверна.</summary>
    DestinationUnavailable,
    /// <summary>Ограниченный поиск совпадений адаптера не установил доступную цель.</summary>
    CollisionExhausted,
    /// <summary>Адаптер установил блокировку целевого файла.</summary>
    Locked,
    /// <summary>Адаптер установил отказ доступа файловой системы.</summary>
    AccessDenied,
    /// <summary>Адаптер установил недостаток места в назначении.</summary>
    DiskFull,
    /// <summary>Конечный срок операции истёк до подтверждённой публикации.</summary>
    TimedOut,
    /// <summary>Вызывающая сторона отменила действие до окончательного результата.</summary>
    Cancelled,
    /// <summary>Ошибка зависимости без раскрытия исходного исключения.</summary>
    DependencyFailure,
    /// <summary>Интерфейс нарушил контракт квитанции, идентичности или окончательной проверки.</summary>
    ProtocolViolation,
    /// <summary>Окончательное действие файловой системы не имеет надёжного подтверждения.</summary>
    PublicationUnconfirmed,
    /// <summary>Вызывающая сторона явно выбрала сохранение занятого целевого файла.</summary>
    ExistingFileSkipped
}

/// <summary>Результат освобождения ресурсов, независимый от публикации готового файла.</summary>
public enum DiskOutputCleanupStatus
{
    /// <summary>Заимствование не получено.</summary>
    NotRequired,
    /// <summary>Все полученные заимствования освобождены.</summary>
    Released,
    /// <summary>Хотя бы одно заимствование не освобождено; владелец обязан сверить временные ресурсы.</summary>
    Failed,
    /// <summary>Освобождение превысило независимый конечный срок.</summary>
    TimedOut
}

/// <summary>Подтверждение публикатором одного готового файла без платформенного пути и утверждения об аудите SQL.</summary>
/// <remarks>LogicalFileName is content, not telemetry. PublicationId must identify the actual completed effect
/// for later platform reconciliation, not merely the authorization/preparation decision.</remarks>
public sealed record DiskPublishedFile(Guid OperationId, Guid ItemId, DiskOutputDestination Destination,
    Guid PublicationId, string LogicalFileName, long Length);

/// <summary>Взаимоисключающие квитанция файла и типизированный результат отсутствия публикации от публикатора.</summary>
public sealed class DiskPublicationOutcome
{
    private DiskPublicationOutcome(DiskOutputStatus status, DiskOutputIssue issue, DiskPublishedFile? file)
    { Status = status; Issue = issue; File = file; }

    /// <summary>Классификация фактических последствий, не выведенная из существования цели.</summary>
    public DiskOutputStatus Status { get; }
    /// <summary>Безопасная диагностика; у успешного подтверждения None.</summary>
    public DiskOutputIssue Issue { get; }
    /// <summary>Присутствует только для Published; операция дополнительно проверяет идентификатор запроса, имя и длину.</summary>
    public DiskPublishedFile? File { get; }

    /// <summary>Фиксирует подтверждение публикатора; неверные метаданные всё ещё должна отклонить операция.</summary>
    public static DiskPublicationOutcome Published(DiskPublishedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new(DiskOutputStatus.Published, DiskOutputIssue.None, file);
    }

    /// <summary>Создаёт типизированный результат без выдуманной квитанции файла.</summary>
    public static DiskPublicationOutcome WithoutPublication(DiskOutputStatus status, DiskOutputIssue issue)
    {
        if (!Enum.IsDefined(status) || status == DiskOutputStatus.Published || !Enum.IsDefined(issue) ||
            issue == DiskOutputIssue.None || !ValidCombination(status, issue))
            throw new ArgumentException("Invalid disk output outcome.");
        return new(status, issue, null);
    }

    private static bool ValidCombination(DiskOutputStatus status, DiskOutputIssue issue) => status switch
    {
        DiskOutputStatus.Cancelled => issue == DiskOutputIssue.Cancelled,
        DiskOutputStatus.Skipped => issue is DiskOutputIssue.Busy or DiskOutputIssue.NotAttempted or
            DiskOutputIssue.CleanupRequired or DiskOutputIssue.OwnerClosed or DiskOutputIssue.ExistingFileSkipped,
        DiskOutputStatus.Unknown => issue is DiskOutputIssue.PublicationUnconfirmed or DiskOutputIssue.ProtocolViolation,
        DiskOutputStatus.Failed => issue is not (DiskOutputIssue.Cancelled or DiskOutputIssue.PublicationUnconfirmed or
            DiskOutputIssue.Busy or DiskOutputIssue.NotAttempted or DiskOutputIssue.CleanupRequired or DiskOutputIssue.OwnerClosed or DiskOutputIssue.ExistingFileSkipped),
        _ => false
    };
}

/// <summary>Наблюдаемый ограниченный жизненный цикл владельца; неуспешное закрытие не отбрасывает неосвобождённые источники скрыто.</summary>
public enum DiskOutputOwnerState
{
    /// <summary>Нет собственных операций и ресурсов; отправка может начаться.</summary>
    Ready,
    /// <summary>Один набор владеет подготовкой, публикацией и очисткой.</summary>
    Running,
    /// <summary>Неосвобождённые источники не более одного элемента блокируют дальнейшие отправки.</summary>
    Quarantined,
    /// <summary>Одно явное восстановление владеет идемпотентной очисткой; публикация запрещена.</summary>
    Recovering,
    /// <summary>Закрытие отменило активную задачу и ожидает её управляемого завершения.</summary>
    Closing,
    /// <summary>Допуск закрыт при неосвобождённых ресурсах; восстановление доступно.</summary>
    ClosedQuarantined,
    /// <summary>Допуск закрыт, все собственные ресурсы освобождены.</summary>
    Closed
}

/// <summary>Явный результат очистки или закрытия без повторения файла и изменения прежней квитанции публикации.</summary>
public sealed record DiskOutputRecoveryResult(DiskOutputOwnerState State, DiskOutputCleanupStatus Cleanup, DiskOutputIssue Issue);

/// <summary>Точный результат элемента с независимой диагностикой ресурсов и интерфейса; опубликованную квитанцию не откатывает.</summary>
public sealed record DiskOutputItemResult(Guid ItemId, DiskPublicationOutcome Publication,
    DiskOutputCleanupStatus Cleanup, DiskOutputIssue WorkflowIssue = DiskOutputIssue.None);

/// <summary>Упорядоченные результаты элементов, включая неисполненные; нет признака успешного пустого или неполного набора.</summary>
public sealed record DiskOutputBatchResult(Guid OperationId, ImmutableArray<DiskOutputItemResult> Items)
{
    /// <summary>Только подтверждённые публикации; неизвестные фиксации и неуспешная очистка не создают выдуманные файлы.</summary>
    public IEnumerable<DiskPublishedFile> PublishedFiles => Items
        .Where(item => item.Publication.Status == DiskOutputStatus.Published)
        .Select(item => item.Publication.File!);
}
