using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Exact original scalar RPC for a read-only procedure whose server result cannot be paged without replacing it.</summary>
/// <remarks>DataAccess owns the connection/command/reader and bounded materialization. Callers supply reviewed
/// read-only procedures only: this primitive may cancel an oversized result and must never dispatch file/mutation
/// workflows. No transaction/retry/SQL wrapper, no resource escapes. Input-only descriptors preserve wire types
/// and omissions. Successful result means the single result set and subsequent completion were observed.</remarks>
public interface IBoundedProcedureQueryExecutor : IDatabaseExecutor
{
    /// <summary>Reads at most maximumRows original rows; overflow or a late server fault returns no partial collection.</summary>
    Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token);
}

/// <summary>Closed original read-result capacity failure without returned rows, SQL, parameter values or hidden counts.</summary>
public sealed class DatabaseResultCapacityException(Guid operationId, bool mayHaveChangedSettings = false) : Exception("Original read result exceeds client capacity.")
{
    /// <summary>Safe execution correlation; not an original result identity or returned row count.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Only the dedicated original catalog read may already have performed source settings initialization.</summary>
    public bool MayHaveChangedSettings { get; } = mayHaveChangedSettings;
}
