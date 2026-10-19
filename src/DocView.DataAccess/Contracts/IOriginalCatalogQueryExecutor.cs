using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Ограниченные исходные RPC дерева и отображения, включая серверную инициализацию настроек.</summary>
/// <remarks>Only sp_TreeSubNodes and sp_DocsList are permitted. Unlike a strictly read-only RPC, a failed,
/// cancelled or oversized response may follow original settings effects; it never proves rollback or permits
/// automatic retry. No file/save/grant workflow may use this capability. DataAccess owns all resources and
/// rejects ambient transactions; caller owns the finite awaited task. An original RETURN without rows is empty.</remarks>
public interface IOriginalCatalogQueryExecutor : IDatabaseExecutor
{
    /// <summary>Получает один исходный набор результатов с входными передаваемыми параметрами; при ошибке неполные строки не возвращает.</summary>
    Task<IReadOnlyList<T>> ReadCatalogProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token);
}

/// <summary>Отмена исходных метаданных с возможными изменениями серверных настроек, без пользовательских данных и утверждения об откате.</summary>
public sealed class DatabaseCatalogReadCanceledException(Guid operationId, bool dispatchAttempted, CancellationToken token) :
    OperationCanceledException("Original catalog read was cancelled.", token)
{
    /// <summary>Безопасная связь отменённой задачи.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Выполнение началось; возможны последствия инициализации источника.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
}
