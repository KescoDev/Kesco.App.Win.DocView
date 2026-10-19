using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Типизированная телеметрия фаз и результатов сохранения; только идентификаторы операций, замкнутые коды, время и фактические идентификаторы.</summary>
/// <remarks>No request objects, hashes, persons, captions, paths or provider messages are diagnostic fields.
/// Actual exceptions go only to the common safe-stack/redaction pipeline; their messages/Data are never rendered.</remarks>
internal static partial class DocumentSaveDiagnosticEvents
{
    /// <summary>Отмечает устойчиво записанный переход; Step — общее проверенное диагностическое поле перечисления.</summary>
    [LoggerMessage(2301, LogLevel.Information, "Archive save {OperationId} recorded {Step}")]
    internal static partial void Phase(ILogger logger, Guid operationId, DocumentSavePhase step);
    /// <summary>Сообщает наблюдаемый пользовательский результат без утверждения об атомарности разных ресурсов.</summary>
    [LoggerMessage(2302, LogLevel.Information, "Archive save {OperationId} ended {Outcome}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, Guid operationId, DocumentSaveOutcome outcome,
        DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Сообщает только безопасные тип зависимости и шаг; владелец удерживает неопределённые подтверждения.</summary>
    [LoggerMessage(2303, LogLevel.Warning, "Archive save {OperationId} dependency failed at {Step}; type {ExceptionType}")]
    internal static partial void Failure(ILogger logger, Guid operationId, DocumentSavePhase step, string exceptionType, Exception exception);

    /// <summary>Неожиданная ошибка зависимости поступает в общую очередь поддержки с безопасными полными стеками исключений.</summary>
    [LoggerMessage(2317, LogLevel.Error, "Archive save {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void Unexpected(ILogger logger, Guid operationId, DocumentSavePhase step, string exceptionType, Exception exception);
    /// <summary>Записывает вид вызова до отправки и чтения восстановления, включая истечение срока в очереди.</summary>
    [LoggerMessage(2318, LogLevel.Information, "Archive save {OperationId} started {Action}; mode {Mode}")]
    internal static partial void Started(ILogger logger, Guid operationId, string action, string mode);
    /// <summary>Фактические подтверждённые реальные идентификаторы и обязательные или завершённые группы, без путей, реквизитов и содержимого аудита.</summary>
    [LoggerMessage(2319, LogLevel.Information, "Archive save {OperationId} receipt at {Step}; archive {ArchiveId}; document {DocumentId}; image {ImageId}; completed {Completed}; required {RequestedCount}")]
    internal static partial void Receipt(ILogger logger, Guid operationId, DocumentSavePhase step, int archiveId, int documentId,
        int imageId, int completed, int requestedCount);
    /// <summary>Сообщает только результат проверки создания из замкнутого набора и длительность, без реквизитов и выбранных лиц.</summary>
    [LoggerMessage(2304, LogLevel.Information, "New document review {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void CreationReviewed(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Сообщает безопасный тип зависимости без сообщений поставщика, путей и закрытых данных черновика.</summary>
    [LoggerMessage(2305, LogLevel.Warning, "New document review {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void CreationFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Сообщает постоянные результат настроек и время без содержимого параметров и значений настроек.</summary>
    [LoggerMessage(2306, LogLevel.Information, "Save preferences {OperationId} ended; write {IsWrite}; outcome {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void PreferencesEnded(ILogger logger, Guid operationId, bool isWrite, string outcome, long elapsedMs);
    /// <summary>Только безопасный тип зависимости; необязательная ошибка настроек не меняет результат сохранённого документа.</summary>
    [LoggerMessage(2307, LogLevel.Warning, "Save preferences {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void PreferencesFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Сообщает об одном поиске текущего типа без названий и реквизитов.</summary>
    [LoggerMessage(2308, LogLevel.Information, "Creation type {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void TypeOptionsRead(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Только тип ошибки из замкнутого набора, без значений поставщика и закрытого черновика.</summary>
    [LoggerMessage(2309, LogLevel.Warning, "Creation type {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void TypeOptionsFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Сообщает об одном поиске Similar при создании без критериев, имён и числа скрытых результатов.</summary>
    [LoggerMessage(2310, LogLevel.Information, "Creation Similar {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void SimilarRead(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Только безопасный тип зависимости из замкнутого набора; без исходных данных процедуры и исходного исключения.</summary>
    [LoggerMessage(2311, LogLevel.Warning, "Creation Similar {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void SimilarFailure(ILogger logger, Guid operationId, string exceptionType);

    /// <summary>Сообщает только проверенные признаки шагов, проблему из замкнутого набора и длительность; без лиц и реквизитов.</summary>
    [LoggerMessage(2312, LogLevel.Information, "Save finalization {OperationId} ended; step {Step}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void FinalizationEnded(ILogger logger, Guid operationId, DocumentSaveRequiredSteps step,
        DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Сообщает частичное подтверждение и безопасный тип ошибки, не утверждая, что прежние фиксации откатились.</summary>
    [LoggerMessage(2313, LogLevel.Warning, "Save finalization {OperationId} failed; confirmed step {Step}; type {ExceptionType}")]
    internal static partial void FinalizationFailure(ILogger logger, Guid operationId, DocumentSaveRequiredSteps step, string exceptionType, Exception exception);

    /// <summary>Сообщает завершение необязательного продолжения без зафиксированных пользовательских параметров и содержимого сообщений.</summary>
    [LoggerMessage(2314, LogLevel.Information, "Save follow-ups {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void FollowUpsEnded(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Сообщает проверенное необязательное действие и проблему из замкнутого набора; уже завершённое сохранение документа остаётся действительным.</summary>
    [LoggerMessage(2315, LogLevel.Information, "Save follow-up {OperationId} step {Step}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void FollowUpEnded(ILogger logger, Guid operationId, DocumentSaveFollowUpKind step, DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Только безопасные тип и действие, без исходного текста исключения, сообщения, тела и реквизитов.</summary>
    [LoggerMessage(2316, LogLevel.Warning, "Save follow-up {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void FollowUpFailure(ILogger logger, Guid operationId, DocumentSaveFollowUpKind step, string exceptionType, Exception exception);

    /// <summary>Сохраняет неожиданные причины ошибок зависимости до преобразования, чтобы журналы поддержки помогали разбирать ошибки после фиксации и необязательные сбои.</summary>
    [LoggerMessage(2320, LogLevel.Error, "Archive save dependency {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void DependencyFault(ILogger logger, Guid operationId, string step, string exceptionType, Exception exception);

    /// <summary>Известные отказ и отмена остаются обычными событиями; только неожиданная ошибка поступает в очередь почты поддержки.</summary>
    internal static void UnexpectedDependency(ILogger logger, Guid operationId, string step, Exception error)
    {
        if (error is DocumentSaveOperationException or OperationCanceledException) return;
        try { DependencyFault(logger, operationId, step, error.GetType().Name, error); } catch { }
    }
}
