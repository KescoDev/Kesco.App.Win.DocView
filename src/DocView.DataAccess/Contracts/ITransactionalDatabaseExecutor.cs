using System.Data;

namespace DocView.DataAccess;

/// <summary>Explicit write boundary; providers supply SQL while DataAccess owns connections, transactions and errors.</summary>
public interface ITransactionalDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Materializes one bounded result set and commits its batch atomically in a ReadCommitted transaction.</summary>
    /// <remarks>
    /// Calls may overlap on separate connections; the provider supplies any stronger SQL locks needed by its invariant.
    /// Cancellation before commit rolls back; a commit/transport failure can leave the outcome unknown.
    /// Callers must reconcile after an error, never retry a write automatically. No transaction/reader escapes this method.
    /// </remarks>
    Task<IReadOnlyList<T>> WriteAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text);
}
