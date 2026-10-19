using System.Collections.Immutable;

namespace DocView.DataAccess;

/// <summary>Точный исходный скалярный RPC процедуры чтения, чей серверный результат нельзя разбить на страницы без замены процедуры.</summary>
/// <remarks>DataAccess owns the connection/command/reader and bounded materialization. Callers supply reviewed
/// read-only procedures only: this primitive may cancel an oversized result and must never dispatch file/mutation
/// workflows. No transaction/retry/SQL wrapper, no resource escapes. Input-only descriptors preserve wire types
/// and omissions. Successful result means the single result set and subsequent completion were observed.</remarks>
public interface IBoundedProcedureQueryExecutor : IDatabaseExecutor
{
    /// <summary>Читает не более maximumRows исходных строк; переполнение и поздняя ошибка сервера не возвращают неполный набор.</summary>
    Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token);
}

/// <summary>Ошибка ёмкости исходного чтения из замкнутого набора без возвращённых строк, SQL, значений параметров и скрытого количества.</summary>
public sealed class DatabaseResultCapacityException(Guid operationId, bool mayHaveChangedSettings = false) : Exception("Original read result exceeds client capacity.")
{
    /// <summary>Безопасная связь выполнения; не исходный идентификатор результата и не число возвращённых строк.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Только специальное исходное чтение каталога уже могло выполнить инициализацию настроек источника.</summary>
    public bool MayHaveChangedSettings { get; } = mayHaveChangedSettings;
}
