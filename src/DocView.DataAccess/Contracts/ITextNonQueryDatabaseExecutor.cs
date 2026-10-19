using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Выполняет исходную текстовую команду без набора результатов с точными скалярными передаваемыми типами и без клиентской транзакции.</summary>
/// <remarks>The connection/command and finite deadline belong to DataAccess. Dispatch uncertainty is retained;
/// cancellation cannot establish rollback. No wrapper SELECT, implicit retry or ambient enlistment is allowed.</remarks>
public interface ITextNonQueryDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Возвращает число затронутых строк драйвера без записи SQL и содержимого параметров в журнал.</summary>
    Task<DatabaseNonQueryResult> ExecuteTextAsync(string operationName, string sql,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token);
}
