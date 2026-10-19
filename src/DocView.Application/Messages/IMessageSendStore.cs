using DocView.Domain;

namespace DocView.Application;

/// <summary>Отделяет фиксацию сообщения и очереди получателей от прежнего нетранзакционного вызова доставки.</summary>
/// <remarks>Each provider owns its connections/resources and current-principal authorization.
/// A committed queue receipt must survive dispatch failure. Neither operation may automatically retry.</remarks>
public interface IMessageSendStore
{
    /// <summary>Повторно проверяет доступ к документу и существование всех выбранных получателей внутри транзакции до вставки; null означает недоступность без записи.</summary>
    Task<MessageQueuedReceipt?> PrepareAsync(MessageSubmission message, CancellationToken token);
    /// <summary>Применяет исходящие правила и запрашивает доставку уже зафиксированного сообщения; false означает недоступность.</summary>
    /// <remarks>Delivery may be asynchronous. Failure/cancellation may leave partial dispatch effects; never create the message again implicitly.</remarks>
    Task<bool> DispatchAsync(MessageQueuedReceipt receipt, CancellationToken token);
}

/// <summary>Адаптер доставки зафиксированного сообщения; рабочий запуск и явная имитация стенда имеют отдельные реализации.</summary>
public interface IMessageDispatcher
{
    /// <summary>Применяет исходящие правила и запускает доставку; ошибка может оставить частичные последствия и не допускает неявного повтора.</summary>
    Task<bool> DispatchAsync(MessageQueuedReceipt receipt,CancellationToken token);
}

/// <summary>Разрешённый контекст составления: реальный оператор и первоначально неотмеченные подписчики документа.</summary>
public sealed record MessageComposeContext(int CurrentEmployeeId,IReadOnlyList<MessageEmployee> Subscribers)
{
    /// <summary>Прежняя настройка чтения для Send одного документа без удаления; при отсутствии настроек используется true.</summary>
    public bool GoToNext {get;init;}=true;
}

/// <summary>Инициализация составления только для чтения; поиск не скрывает отметок сообщений и записи.</summary>
public interface IMessageComposeReader
{
    /// <summary>Перепроверяет все выбранные документы и возвращает не более 10000 различных подписчиков; null означает недоступность документов или оператора.</summary>
    Task<MessageComposeContext?> LoadAsync(IReadOnlyList<int> documents,CancellationToken token);
}

/// <summary>Безопасная ошибка поставщика для составления сообщения; исходные сообщения БД, тела и получатели не раскрываются.</summary>
public sealed class MessageSendException(string operationId) : Exception("Message send failed.")
{
    /// <summary>Несекретный токен связи для рабочей диагностики.</summary>
    public string OperationId { get; } = operationId;
}
