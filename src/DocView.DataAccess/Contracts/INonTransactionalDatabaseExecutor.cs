using System.Data;

namespace DocView.DataAccess;

/// <summary>Explicit boundary for legacy procedures whose writes and external effects are intentionally not one transaction.</summary>
/// <remarks>Used for message dispatch after the separate message/queue commit. Failure or cancellation can leave
/// partial effects. The caller must reconcile rather than retry. Connections/results are owned by the executor.</remarks>
public interface INonTransactionalDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Executes an autocommit batch with finite timeout, cancellation and sanitized errors; never implicitly retries.</summary>
    Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName,string sql,object? parameters,
        CancellationToken token,CommandType commandType=CommandType.Text);
}
