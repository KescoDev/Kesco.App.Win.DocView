namespace DocView.DataAccess;

/// <summary>Bounded original local archive discovery, including its server-owned preliminary replication effects.</summary>
/// <remarks>This is not a read-only RPC. It permits only sp_АрхивыИзображенийЛокальные and never retries,
/// wraps a transaction or returns partial rows. A cancelled, oversized or late failed response can follow
/// replication dispatch; callers must expose uncertainty instead of automatically invoking discovery again.</remarks>
public interface IOriginalArchiveDiscoveryExecutor
{
    /// <summary>Owns the connection and reader until original completion; preserves an empty eligible archive list.</summary>
    Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token);
}

/// <summary>Discovery stopped without a complete result; original replication effects may have occurred.</summary>
public sealed class DatabaseArchiveDiscoveryCapacityException(Guid operationId) : Exception("Original archive discovery exceeds client capacity.")
{
    /// <summary>Safe operation correlation, without archive locations or original row content.</summary>
    public Guid OperationId { get; } = operationId;
}

/// <summary>Cancellation retains whether original discovery dispatch was entered; it never proves rollback.</summary>
public sealed class DatabaseArchiveDiscoveryCanceledException(Guid operationId, bool dispatchAttempted, CancellationToken token) :
    OperationCanceledException("Original archive discovery was cancelled.", token)
{
    /// <summary>Safe operation correlation.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Replication effects are possible after entering the original RPC.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
}
