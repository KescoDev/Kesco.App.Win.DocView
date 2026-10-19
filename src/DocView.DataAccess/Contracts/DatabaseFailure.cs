using DocView.Application;

namespace DocView.DataAccess;

/// <summary>Категории ошибок БД, понятные адаптерам поставщиков без разбора исключений драйвера.</summary>
public enum DatabaseFailureKind
{
    /// <summary>Истёк срок команды или соединения.</summary>
    Timeout,
    /// <summary>Сервер или транспорт недоступны.</summary>
    Unavailable,
    /// <summary>Подтверждённый пользователь не может выполнить запрошенную операцию.</summary>
    AccessDenied,
    /// <summary>Контракт SQL или выполнение сервера завершились ошибкой по другой причине.</summary>
    Execution
}

/// <summary>Безопасная ошибка выполнения; исходные ошибки SQL не выдаются как сообщения интерфейса и успешный пустой результат.</summary>
public sealed class DatabaseFailureException : Exception, ISqlDiagnosticFailure
{
    /// <summary>Безопасная классификация ошибки для адаптера хранения.</summary>
    public DatabaseFailureKind Kind { get; }
    /// <summary>Связывает пользовательскую ошибку с централизованным диагностическим событием.</summary>
    public Guid OperationId { get; }
    /// <summary>Предпринята фиксация или нетранзакционная запись; до рассмотрения повтора вызывающая сторона обязана сверить состояние сервера.</summary>
    public bool CommitOutcomeUnknown { get; }
    /// <inheritdoc />
    public bool SqlDiagnosticPublished { get; internal set; }

    /// <summary>Записывает безопасную категорию и идентификатор связи после обработки исходной ошибки БД исполнителем.</summary>
    public DatabaseFailureException(DatabaseFailureKind kind, Guid operationId, bool commitOutcomeUnknown = false)
        : base($"Database operation failed ({kind}, {operationId}).")
    {
        Kind = kind;
        OperationId = operationId;
        CommitOutcomeUnknown = commitOutcomeUnknown;
    }
}
