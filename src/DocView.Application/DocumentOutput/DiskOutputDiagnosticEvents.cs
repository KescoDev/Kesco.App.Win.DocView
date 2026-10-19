using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Закрытый набор стадий вывода; имена не поступают из документов, путей, получателей и данных поставщика.</summary>
internal enum DiskOutputDiagnosticStep { SourceAcquire, DestinationPrepare, FinalRights, Publication, DestinationCleanup, SourceCleanup }

/// <summary>Типизированная телеметрия вывода в общем журнале; исходное и готовое содержимое и пути не включаются в поля.</summary>
internal static partial class DiskOutputDiagnosticEvents
{
    [LoggerMessage(2340, LogLevel.Information, "Disk output {OperationId} started; mode {Mode}; count {Count}")]
    internal static partial void Started(ILogger logger, Guid operationId, DiskOutputCollisionIntent mode, int count);
    [LoggerMessage(2341, LogLevel.Information, "Disk output {OperationId} item {ItemId} entered {Step}")]
    internal static partial void Stage(ILogger logger, Guid operationId, Guid itemId, DiskOutputDiagnosticStep step);
    [LoggerMessage(2342, LogLevel.Information, "Disk output {OperationId} item {ItemId} ended {Status}; issue {IssueCode}; cleanup {Outcome}; dispatch attempted {DispatchAttempted}; elapsed {ElapsedMs} ms")]
    internal static partial void ItemEnded(ILogger logger, Guid operationId, Guid itemId, DiskOutputStatus status,
        DiskOutputIssue issueCode, DiskOutputCleanupStatus outcome, bool dispatchAttempted, long elapsedMs);
    [LoggerMessage(2343, LogLevel.Error, "Disk output {OperationId} item {ItemId} failed at {Step}; type {ExceptionType}")]
    internal static partial void Failed(ILogger logger, Guid operationId, Guid itemId, DiskOutputDiagnosticStep step, string exceptionType, Exception exception);
    [LoggerMessage(2344, LogLevel.Warning, "Disk output {OperationId} refused; issue {IssueCode}")]
    internal static partial void Refused(ILogger logger, Guid operationId, DiskOutputIssue issueCode);
    [LoggerMessage(2345, LogLevel.Information, "Disk output {OperationId} cleanup recovery ended {Status}; issue {IssueCode}; elapsed {ElapsedMs} ms")]
    internal static partial void Recovered(ILogger logger, Guid operationId, DiskOutputOwnerState status, DiskOutputIssue issueCode, long elapsedMs);
    [LoggerMessage(2346, LogLevel.Information, "Disk output {OperationId} item {ItemId} final rights ended; issue {IssueCode}")]
    internal static partial void Rights(ILogger logger, Guid operationId, Guid itemId, DiskOutputIssue issueCode);
    [LoggerMessage(2347, LogLevel.Information, "Disk output {OperationId} batch ended; count {Count}; elapsed {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, Guid operationId, int count, long elapsedMs);
}
