using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Замкнутые реальные файловые операции, независимые от пользовательских данных и содержимого протокола.</summary>
internal enum NativeSaveDiagnosticStep { StageTemp, VerifyTemp, InspectCanonical, ReleaseOwned }
/// <summary>Телеметрия реального рабочего процесса через те же общий журнал и очистку чувствительных данных, что SQL и слой приложения.</summary>
internal static partial class NativeSaveDiagnosticEvents
{
    [LoggerMessage(2360, LogLevel.Information, "Native save {OperationId} started {Step}")]
    internal static partial void Started(ILogger logger, Guid operationId, NativeSaveDiagnosticStep step);
    [LoggerMessage(2361, LogLevel.Information, "Native save {OperationId} ended {Step}; outcome {Outcome}; elapsed {ElapsedMs} ms")]
    internal static partial void Ended(ILogger logger, Guid operationId, NativeSaveDiagnosticStep step, string outcome, long elapsedMs);
    [LoggerMessage(2362, LogLevel.Warning, "Native save {OperationId} worker refused {Step}; issue {IssueCode}")]
    internal static partial void Refused(ILogger logger, Guid operationId, NativeSaveDiagnosticStep step, DocumentSaveIssue issueCode);
    [LoggerMessage(2363, LogLevel.Error, "Native save {OperationId} failed at {Step}; type {ExceptionType}")]
    internal static partial void Failed(ILogger logger, Guid operationId, NativeSaveDiagnosticStep step, string exceptionType, Exception exception);
}
