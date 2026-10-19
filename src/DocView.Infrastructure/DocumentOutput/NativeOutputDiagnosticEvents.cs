using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

internal enum NativeOutputDiagnosticStep { CaptureChoices, CaptureSource, CurrentFacts, ReleaseAudit, MarkedOutput, PrintPrepare, PrintRender, PrintPreview, Close }
/// <summary>События реального исполнителя вывода в общем журнале; только замкнутые коды, безопасная связь и фактические идентификаторы аудита.</summary>
internal static partial class NativeOutputDiagnosticEvents
{
    [LoggerMessage(2370, LogLevel.Information, "Native output {OperationId} entered {Step}")]
    internal static partial void Stage(ILogger logger, Guid operationId, NativeOutputDiagnosticStep step);
    [LoggerMessage(2371, LogLevel.Information, "Native output {OperationId} ended {Step}; outcome {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, Guid operationId, NativeOutputDiagnosticStep step, string outcome, long elapsedMs);
    [LoggerMessage(2372, LogLevel.Information, "Native output {OperationId} item {ItemId} audit ended {Status}; issue {IssueCode}; log {LogId}")]
    internal static partial void Audit(ILogger logger, Guid operationId, Guid itemId, DocumentReleaseAuditStatus status,
        DocumentReleaseIssue issueCode, int logId);
    [LoggerMessage(2373, LogLevel.Error, "Native output {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void Failed(ILogger logger, Guid operationId, NativeOutputDiagnosticStep step, string exceptionType, Exception exception);
    [LoggerMessage(2374, LogLevel.Warning, "Native output {OperationId} refused {Step}; issue {IssueCode}")]
    internal static partial void Refused(ILogger logger, Guid operationId, NativeOutputDiagnosticStep step, DeliveryIssue issueCode);
    [LoggerMessage(2375, LogLevel.Information, "Native mail {OperationId} item {ItemId} original audit mark log {LogId}; recipient count {Count}")]
    internal static partial void MailAudit(ILogger logger, Guid operationId, Guid itemId, int logId, int count);
    [LoggerMessage(2376, LogLevel.Information, "Native output {OperationId} item {ItemId} captured document {DocumentId} image {ImageId}")]
    internal static partial void Captured(ILogger logger, Guid operationId, Guid itemId, int documentId, int imageId);
    [LoggerMessage(2377, LogLevel.Information, "Native print {OperationId} item {ItemId} original audit log {LogId}")]
    internal static partial void PrintAudit(ILogger logger, Guid operationId, Guid itemId, int logId);
}
