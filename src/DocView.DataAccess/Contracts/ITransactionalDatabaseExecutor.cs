using System.Data;

namespace DocView.DataAccess;

/// <summary>Явная граница записи; поставщики задают SQL, DataAccess владеет соединениями, транзакциями и ошибками.</summary>
public interface ITransactionalDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Создаёт один ограниченный набор результатов и атомарно фиксирует его команды в транзакции ReadCommitted.</summary>
    /// <remarks>
    /// Calls may overlap on separate connections; the provider supplies any stronger SQL locks needed by its invariant.
    /// Cancellation before commit rolls back; a commit/transport failure can leave the outcome unknown.
    /// Callers must reconcile after an error, never retry a write automatically. No transaction/reader escapes this method.
    /// </remarks>
    Task<IReadOnlyList<T>> WriteAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text);
}
