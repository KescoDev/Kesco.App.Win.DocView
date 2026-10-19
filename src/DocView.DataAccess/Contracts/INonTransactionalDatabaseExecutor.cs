using System.Data;

namespace DocView.DataAccess;

/// <summary>Явная граница прежних процедур, чьи записи и внешние действия намеренно не составляют одну транзакцию.</summary>
/// <remarks>Used for original settings/rule/saved-query commands and message dispatch after the separate queue commit. Ambient transactions
/// are rejected before connection open; no implicit client transaction or retry is introduced. Failure or cancellation can leave
/// partial effects. The caller must reconcile rather than retry. Connections/results are owned by the executor.</remarks>
public interface INonTransactionalDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Выполняет набор с автоматической фиксацией, конечным сроком, отменой и безопасными ошибками; не повторяет неявно.</summary>
    Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken token, CommandType commandType = CommandType.Text);
}
