using DocView.Domain;

namespace DocView.Application;

/// <summary>Граница закрытого журнала, отдельная от прежнего предметного аудита почты и печати. Не содержит черновика, тела и пути.</summary>
/// <remarks>Atomic create and expected-state transitions must be durable before returning. The owner supplies
/// finite cancellable I/O. A dispatched record permanently forbids another send under the same identity.
/// Implementations must not add writes to legacy DB fields; local journal and business audit are separate.</remarks>
public interface IDeliveryAttemptStore
{
    /// <summary>Читает известный идентификатор; отсутствие записи отличается от недоступности журнала.</summary>
    ValueTask<DeliveryAttempt?> ReadAsync(Guid id, CancellationToken token);
    /// <summary>Атомарно резервирует идентификатор; false означает резервирование другим владельцем.</summary>
    ValueTask<bool> CreateAsync(DeliveryAttempt attempt, CancellationToken token);
    /// <summary>Устойчиво переводит только точную ожидаемую запись в новое состояние; false — конфликт, а не разрешение отправки.</summary>
    ValueTask<bool> ReplaceAsync(DeliveryAttempt expected, DeliveryAttempt updated, CancellationToken token);
}

/// <summary>Запись журнала, связанная с SHA256 неизменного запроса; внешняя квитанция остаётся закрытой.</summary>
public sealed record DeliveryAttempt(Guid IntentId, string Fingerprint, bool Dispatched, DeliveryReceipt? Receipt)
{
    /// <summary>Исходный исполнитель проверил окончательное отсутствие предметных последствий; старые журналы используют false. CleanupFailed всё ещё требует запроса исходному владельцу; этот признак не разрешает новую отправку.</summary>
    public bool VerifiedNotStarted { get; init; }
    /// <summary>Закрытая область механизма и исполнителя отправителя; отсутствие исторических подтверждений не разрешает окончательное восстановление.</summary>
    public string? TerminalAuthority { get; init; }
    /// <summary>Исключает закрытые отпечатки запросов и внешние идентификаторы из случайной диагностики.</summary>
    public override string ToString() => nameof(DeliveryAttempt);
}

/// <summary>Исходное журнальное подтверждение доверенного исполнителя об окончательном отсутствии предметных последствий точных исходных данных.</summary>
/// <remarks>Created only after authoritative correlation and terminal abort. A missing record, rejected query,
/// timeout, lost response or access refusal is not evidence. Contains no plaintext capture data.</remarks>
public sealed record DeliveryTerminalEvidence(Guid IntentId, string Fingerprint, string Authority)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DeliveryTerminalEvidence);
}

/// <summary>Наблюдение сверки, отделяющее обычную квитанцию от необязательного достоверного окончательного подтверждения.</summary>
public sealed record DeliveryReconciliation(DeliveryReceipt Receipt, DeliveryTerminalEvidence? TerminalEvidence = null)
{
    /// <inheritdoc />
    public override string ToString() => nameof(DeliveryReconciliation);
}

/// <summary>Завершённая подготовка потребителя, сохраняющая точные удержания источников исполнителя до освобождения.</summary>
/// <remarks>Release is idempotent and retries failed independent close steps. Never delete an original source,
/// acknowledged output or published target. Native I/O and cleanup must honor finite tokens/deadlines.</remarks>
public interface IPreparedDelivery
{
    /// <summary>Частичный отказ получения, передаваемый только для удержания и освобождения координатором всех дескрипторов.</summary>
    DeliveryIssue PreparationIssue => DeliveryIssue.None;
    /// <summary>Освобождает только переданные дескрипторы и удержания после завершения ожидаемой транспортной операции.</summary>
    ValueTask ReleaseAsync(CancellationToken token);
}

/// <summary>Безопасный отказ подготовки или полномочий до транспортной отправки.</summary>
public sealed class DeliveryRefusalException(DeliveryIssue issue) : Exception("Delivery preparation refused.")
{
    /// <summary>Типизированная причина; не строка поставщика или документа.</summary>
    public DeliveryIssue Issue { get; } = issue == DeliveryIssue.None || !Enum.IsDefined(issue) ? DeliveryIssue.PreparationFailed : issue;
}
