using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Typed B13 phase/outcome telemetry; only operation IDs, closed codes, timing and actual IDs.</summary>
/// <remarks>No request objects, hashes, persons, captions, paths, provider messages or raw exceptions reach ILogger.</remarks>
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
    internal static partial void Failure(ILogger logger, Guid operationId, DocumentSavePhase step, string exceptionType);
}
