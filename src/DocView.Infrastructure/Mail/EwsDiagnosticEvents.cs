using System.Net;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Замкнутая классификация поддержки; нераспознанные данные поставщика не становятся диагностическими значениями.</summary>
internal enum EwsProtocolDiagnosticIssue { NoError, AccessDenied, ImpersonationDenied, ItemNotFound, InvalidChangeKey, ServerBusy, Unknown }
/// <summary>Общая безопасная диагностика сети и протоколов. Без URL, SOAP/MessageText, учётных данных, ящика и непрозрачных идентификаторов EWS.</summary>
internal static partial class EwsDiagnosticEvents
{
    internal static EwsProtocolDiagnosticIssue Classify(string code) => code switch
    {
        "NoError" => EwsProtocolDiagnosticIssue.NoError,
        "ErrorAccessDenied" => EwsProtocolDiagnosticIssue.AccessDenied,
        "ErrorImpersonationDenied" => EwsProtocolDiagnosticIssue.ImpersonationDenied,
        "ErrorItemNotFound" => EwsProtocolDiagnosticIssue.ItemNotFound,
        "ErrorInvalidChangeKey" => EwsProtocolDiagnosticIssue.InvalidChangeKey,
        "ErrorServerBusy" => EwsProtocolDiagnosticIssue.ServerBusy,
        _ => EwsProtocolDiagnosticIssue.Unknown
    };
    [LoggerMessage(2390, LogLevel.Information, "EWS request {RequestId} started {Operation}")]
    internal static partial void Started(ILogger logger, Guid requestId, string operation);
    [LoggerMessage(2391, LogLevel.Information, "EWS request {RequestId} HTTP ended {Operation}; status {Status}; elapsed {ElapsedMs} ms")]
    internal static partial void HttpEnded(ILogger logger, Guid requestId, string operation, HttpStatusCode status, long elapsedMs);
    [LoggerMessage(2392, LogLevel.Information, "EWS request {RequestId} protocol ended {Operation}; issue {IssueCode}")]
    internal static partial void ProtocolEnded(ILogger logger, Guid requestId, string operation, EwsProtocolDiagnosticIssue issueCode);
    [LoggerMessage(2393, LogLevel.Error, "EWS request {RequestId} failed {Operation}; type {ExceptionType}")]
    internal static partial void Failed(ILogger logger, Guid requestId, string operation, string exceptionType, Exception exception);
    [LoggerMessage(2394, LogLevel.Warning, "EWS request {RequestId} refused {Operation}; issue {IssueCode}")]
    internal static partial void Refused(ILogger logger, Guid requestId, string operation, DeliveryIssue issueCode);
}
