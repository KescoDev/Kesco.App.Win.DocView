using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Typed B13 phase/outcome telemetry; only operation IDs, closed codes, timing and actual IDs.</summary>
/// <remarks>No request objects, hashes, persons, captions, paths or provider messages are diagnostic fields.
/// Actual exceptions go only to the common safe-stack/redaction pipeline; their messages/Data are never rendered.</remarks>
internal static partial class DocumentSaveDiagnosticEvents
{
    /// <summary>Marks a durably recorded transition; Step is the common reviewed enum diagnostic field.</summary>
    [LoggerMessage(2301, LogLevel.Information, "Archive save {OperationId} recorded {Step}")]
    internal static partial void Phase(ILogger logger, Guid operationId, DocumentSavePhase step);
    /// <summary>Reports the observed user outcome without asserting cross-resource atomicity.</summary>
    [LoggerMessage(2302, LogLevel.Information, "Archive save {OperationId} ended {Outcome}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, Guid operationId, DocumentSaveOutcome outcome,
        DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Reports safe dependency type/step only; the owner retains uncertain evidence.</summary>
    [LoggerMessage(2303, LogLevel.Warning, "Archive save {OperationId} dependency failed at {Step}; type {ExceptionType}")]
    internal static partial void Failure(ILogger logger, Guid operationId, DocumentSavePhase step, string exceptionType, Exception exception);

    /// <summary>Unexpected dependency fault enters the common support queue with safe full exception stacks.</summary>
    [LoggerMessage(2317, LogLevel.Error, "Archive save {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void Unexpected(ILogger logger, Guid operationId, DocumentSavePhase step, string exceptionType, Exception exception);
    /// <summary>Records the invocation kind before dispatch/recovery reads, including queued timeout.</summary>
    [LoggerMessage(2318, LogLevel.Information, "Archive save {OperationId} started {Action}; mode {Mode}")]
    internal static partial void Started(ILogger logger, Guid operationId, string action, string mode);
    /// <summary>Actual confirmed native identities and required/completed groups, without paths/requisites or audit contents.</summary>
    [LoggerMessage(2319, LogLevel.Information, "Archive save {OperationId} receipt at {Step}; archive {ArchiveId}; document {DocumentId}; image {ImageId}; completed {Completed}; required {RequestedCount}")]
    internal static partial void Receipt(ILogger logger, Guid operationId, DocumentSavePhase step, int archiveId, int documentId,
        int imageId, int completed, int requestedCount);
    /// <summary>Reports only closed creation-review outcome and duration, never requisites or selected persons.</summary>
    [LoggerMessage(2304, LogLevel.Information, "New document review {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void CreationReviewed(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Reports safe dependency type without provider messages, paths or private draft data.</summary>
    [LoggerMessage(2305, LogLevel.Warning, "New document review {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void CreationFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Reports fixed preference outcome/timing without option contents or any settings values.</summary>
    [LoggerMessage(2306, LogLevel.Information, "Save preferences {OperationId} ended; write {IsWrite}; outcome {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void PreferencesEnded(ILogger logger, Guid operationId, bool isWrite, string outcome, long elapsedMs);
    /// <summary>Safe dependency type only; an optional settings error never changes the saved-document result.</summary>
    [LoggerMessage(2307, LogLevel.Warning, "Save preferences {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void PreferencesFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Reports one current type lookup without captions or requisites.</summary>
    [LoggerMessage(2308, LogLevel.Information, "Creation type {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void TypeOptionsRead(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Closed failure type only, excluding provider or private draft values.</summary>
    [LoggerMessage(2309, LogLevel.Warning, "Creation type {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void TypeOptionsFailure(ILogger logger, Guid operationId, string exceptionType);
    /// <summary>Reports one creation Similar lookup without criteria, names or hidden result counts.</summary>
    [LoggerMessage(2310, LogLevel.Information, "Creation Similar {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void SimilarRead(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Closed safe dependency type only; never original procedure payload or raw exception.</summary>
    [LoggerMessage(2311, LogLevel.Warning, "Creation Similar {OperationId} dependency failed; type {ExceptionType}")]
    internal static partial void SimilarFailure(ILogger logger, Guid operationId, string exceptionType);

    /// <summary>Reports only verified step flags, a closed issue and duration; no persons or requisites.</summary>
    [LoggerMessage(2312, LogLevel.Information, "Save finalization {OperationId} ended; step {Step}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void FinalizationEnded(ILogger logger, Guid operationId, DocumentSaveRequiredSteps step,
        DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Reports partial confirmation and a safe error type, without claiming earlier commits were rolled back.</summary>
    [LoggerMessage(2313, LogLevel.Warning, "Save finalization {OperationId} failed; confirmed step {Step}; type {ExceptionType}")]
    internal static partial void FinalizationFailure(ILogger logger, Guid operationId, DocumentSaveRequiredSteps step, string exceptionType, Exception exception);

    /// <summary>Reports optional continuation completion without any captured user options or message contents.</summary>
    [LoggerMessage(2314, LogLevel.Information, "Save follow-ups {OperationId} ended {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void FollowUpsEnded(ILogger logger, Guid operationId, string outcome, long elapsedMs);
    /// <summary>Reports a reviewed optional action and closed issue; the already complete document save remains valid.</summary>
    [LoggerMessage(2315, LogLevel.Information, "Save follow-up {OperationId} step {Step}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void FollowUpEnded(ILogger logger, Guid operationId, DocumentSaveFollowUpKind step, DocumentSaveIssue issueCode, long elapsedMs);
    /// <summary>Safe type/action only, never original exception text or message/body/requisites.</summary>
    [LoggerMessage(2316, LogLevel.Warning, "Save follow-up {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void FollowUpFailure(ILogger logger, Guid operationId, DocumentSaveFollowUpKind step, string exceptionType, Exception exception);

    /// <summary>Preserves unexpected dependency causes before translation, so committed/optional failures can be debugged from support logs.</summary>
    [LoggerMessage(2320, LogLevel.Error, "Archive save dependency {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void DependencyFault(ILogger logger, Guid operationId, string step, string exceptionType, Exception exception);

    /// <summary>Known refusal/cancellation stays on its ordinary event; only an unexpected fault enters the support-email queue.</summary>
    internal static void UnexpectedDependency(ILogger logger, Guid operationId, string step, Exception error)
    {
        if (error is DocumentSaveOperationException or OperationCanceledException) return;
        try { DependencyFault(logger, operationId, step, error.GetType().Name, error); } catch { }
    }
}
