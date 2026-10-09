using DocView.Application;

namespace DocView.DataAccess;

/// <summary>Database failure categories understood by provider adapters without inspecting driver exceptions.</summary>
public enum DatabaseFailureKind
{
    /// <summary>The command or connection deadline expired.</summary>
    Timeout,
    /// <summary>The server or transport was unavailable.</summary>
    Unavailable,
    /// <summary>The authenticated principal cannot perform the requested operation.</summary>
    AccessDenied,
    /// <summary>The SQL contract or server execution failed for another reason.</summary>
    Execution
}

/// <summary>Sanitized execution failure; raw SQL errors are not exposed as UI messages or an empty successful result.</summary>
public sealed class DatabaseFailureException : Exception, ISqlDiagnosticFailure
{
    /// <summary>Safe failure classification for the persistence adapter.</summary>
    public DatabaseFailureKind Kind { get; }
    /// <summary>Links a user-visible failure to the centralized diagnostic event.</summary>
    public Guid OperationId { get; }
    /// <summary>A commit or nontransactional write was attempted; callers must reconcile server state before considering a retry.</summary>
    public bool CommitOutcomeUnknown { get; }
    /// <inheritdoc />
    public bool SqlDiagnosticPublished { get; internal set; }

    /// <summary>Records a safe category and correlation ID after the executor has processed the original database fault.</summary>
    public DatabaseFailureException(DatabaseFailureKind kind, Guid operationId, bool commitOutcomeUnknown = false)
        : base($"Database operation failed ({kind}, {operationId}).")
    {
        Kind = kind;
        OperationId = operationId;
        CommitOutcomeUnknown = commitOutcomeUnknown;
    }
}
