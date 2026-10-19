using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Bounded original tree/display RPCs, including their server-owned settings initialization effects.</summary>
/// <remarks>Only sp_TreeSubNodes and sp_DocsList are permitted. Unlike a strictly read-only RPC, a failed,
/// cancelled or oversized response may follow original settings effects; it never proves rollback or permits
/// automatic retry. No file/save/grant workflow may use this capability. DataAccess owns all resources and
/// rejects ambient transactions; caller owns the finite awaited task. An original RETURN without rows is empty.</remarks>
public interface IOriginalCatalogQueryExecutor : IDatabaseExecutor
{
    /// <summary>Consumes one original result set with input-only wire parameters; returns no partial rows on failure.</summary>
    Task<IReadOnlyList<T>> ReadCatalogProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token);
}

/// <summary>Original metadata cancellation with possible server settings effects, never user payload or a rollback claim.</summary>
public sealed class DatabaseCatalogReadCanceledException(Guid operationId, bool dispatchAttempted, CancellationToken token) :
    OperationCanceledException("Original catalog read was cancelled.", token)
{
    /// <summary>Sanitized correlation for the cancelled task.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Execution was entered; source initialization effects may have occurred.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
}
