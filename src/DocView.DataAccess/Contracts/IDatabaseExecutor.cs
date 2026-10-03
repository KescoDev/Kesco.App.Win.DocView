using System.Data;

namespace DocView.DataAccess;

/// <summary>The only database execution boundary available to persistence providers; exposes no connection or reader.</summary>
public interface IDatabaseExecutor
{
    /// <summary>Executes a parameterized, bounded query and returns owned materialized rows after disposing database resources.</summary>
    /// <remarks>
    /// The provider owns SQL and mapping types, and must bound collection queries in SQL.
    /// operationName is a stable diagnostic name, never SQL or user content. Calls may overlap;
    /// the executor owns a separate pooled connection per operation. No implicit retries or writes.
    /// </remarks>
    Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text);
}
