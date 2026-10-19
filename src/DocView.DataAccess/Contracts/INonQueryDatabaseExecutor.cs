using System.Collections.Immutable;
using System.Data;

namespace DocView.DataAccess;

/// <summary>Выполняет исходную хранимую процедуру без набора результатов и без добавления клиентской транзакции.</summary>
/// <remarks>Used by source-compatible persistence adapters that need Output/InputOutput/ReturnValue observations.
/// The executor owns the pooled connection and command; callers own the awaited task and immutable descriptors.
/// Calls may overlap, have a finite open/execution deadline and never retry. No SQL wrapper or row projection is
/// substituted for the RPC. Ambient transactions are rejected before opening a connection. Failed execution
/// preserves observed parameter values, which may still equal their initial inputs and do not prove completion.</remarks>
public interface INonQueryDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Выполняет точный RPC и после завершения возвращает затронутые строки и непреобразованные наблюдения выходных параметров.</summary>
    /// <param name="operationName">Stable reviewed diagnostic name; never user content or SQL.</param>
    /// <param name="procedureName">Original stored procedure name owned by the SQL Server persistence adapter.</param>
    /// <param name="parameters">Exact scalar wire descriptors; absent optional parameters remain absent.</param>
    /// <param name="token">Cancellation propagated through connection open and execution.</param>
    /// <exception cref="DatabaseNonQueryException">Execution failed; outputs and dispatch uncertainty remain available.</exception>
    /// <exception cref="DatabaseNonQueryCanceledException">Caller cancelled; observations do not establish rollback.</exception>
    Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token);
}

/// <summary>Неизменное описание скалярного параметра ADO.NET без неявного преобразования Unicode, размера и NULL.</summary>
/// <remarks>Only immutable scalar values used by the legacy wrappers are accepted. Null is an explicit SQL NULL,
/// not an omitted parameter. A null Size/Precision/Scale leaves the corresponding SqlParameter property unset,
/// preserving original driver inference. This data is private execution input and must never enter diagnostics.</remarks>
public sealed class DatabaseProcedureParameter
{
    /// <summary>Исходное имя параметра с префиксом @.</summary>
    public string Name { get; }
    /// <summary>Исходный передаваемый тип SQL Server, независимый от объявленного преобразования хранимой процедуры.</summary>
    public SqlDbType Type { get; }
    /// <summary>Исходное направление; InputOutput не означает возврата изменённого значения сервером.</summary>
    public ParameterDirection Direction { get; }
    /// <summary>Неизменный скалярный ввод, включая DBNull для явного SQL NULL.</summary>
    public object Value { get; }
    /// <summary>Явный размер только при задании исходной оболочкой; null сохраняет определение драйвером.</summary>
    public int? Size { get; }
    /// <summary>Явная числовая точность; иначе значение драйвера по умолчанию не меняется.</summary>
    public byte? Precision { get; }
    /// <summary>Явный числовой масштаб; иначе значение драйвера по умолчанию не меняется.</summary>
    public byte? Scale { get; }

    /// <summary>Фиксирует один исходный скалярный параметр без нормализации имени, типа и значения.</summary>
    public DatabaseProcedureParameter(string name, SqlDbType type, object? value,
        ParameterDirection direction = ParameterDirection.Input, int? size = null, byte? precision = null, byte? scale = null)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 || name[0] != '@') throw new ArgumentException("Invalid parameter name.", nameof(name));
        if (!Enum.IsDefined(type) || type is SqlDbType.Structured or SqlDbType.Udt) throw new ArgumentOutOfRangeException(nameof(type));
        if (!Enum.IsDefined(direction)) throw new ArgumentOutOfRangeException(nameof(direction));
        if (size is < -1) throw new ArgumentOutOfRangeException(nameof(size));
        if (value is not null and not DBNull and not string and not bool and not byte and not short and not int and not long and
            not float and not double and not decimal and not DateTime and not DateTimeOffset and not TimeSpan and not Guid)
            throw new ArgumentException("Only immutable scalar parameter values are supported.", nameof(value));
        Name = name; Type = type; Value = value ?? DBNull.Value; Direction = direction;
        Size = size; Precision = precision; Scale = scale;
    }

    /// <summary>Предотвращает случайное раскрытие скалярного значения стандартным форматированием объекта.</summary>
    public override string ToString() => nameof(DatabaseProcedureParameter);
}

/// <summary>Непреобразованное значение драйвера, наблюдаемое до освобождения команды, включая SQL NULL.</summary>
/// <remarks>Persistence alone interprets it. A value on failure can be an unchanged input, not a new receipt.
/// Output values are sensitive execution data, never diagnostic fields or proof that a file operation succeeded.</remarks>
public sealed class DatabaseParameterObservation(string name, object? value)
{
    /// <summary>Исходное имя выходного параметра.</summary>
    public string Name { get; } = name;
    /// <summary>Точное наблюдение драйвера без удаления пробелов, принудительного приведения идентификатора и замены NULL нулём.</summary>
    public object? Value { get; } = value;
    /// <summary>Стандартное форматирование исключает наблюдаемое значение.</summary>
    public override string ToString() => nameof(DatabaseParameterObservation);
}

/// <summary>Успешный результат ExecuteNonQuery; значение затронутых строк -1 при NOCOUNT не означает ошибку операции.</summary>
public sealed class DatabaseNonQueryResult(Guid operationId, int affectedRows, ImmutableArray<DatabaseParameterObservation> outputs)
{
    /// <summary>Диагностическая связь, созданная исполнителем, без SQL и значений параметров.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Исходное неизменённое число строк драйвера.</summary>
    public int AffectedRows { get; } = affectedRows;
    /// <summary>Наблюдения Output, InputOutput и ReturnValue, зафиксированные после получения всех результатов RPC.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
    /// <summary>Стандартное форматирование исключает все выходные значения.</summary>
    public override string ToString() => nameof(DatabaseNonQueryResult);
}

/// <summary>Безопасная ошибка команды без набора результатов с сохранением выходных наблюдений для сверки точных идентификаторов.</summary>
/// <remarks>No driver message, connection string, SQL or inner exception escapes the execution boundary.
/// DispatchAttempted is conservative: it is set before entering ExecuteNonQueryAsync, not a confirmed commit.</remarks>
public sealed class DatabaseNonQueryException(DatabaseFailureException failure, ImmutableArray<DatabaseParameterObservation> outputs) :
    Exception("Original database nonquery did not complete."), DocView.Application.ISqlDiagnosticFailure
{
    /// <inheritdoc />
    public bool SqlDiagnosticPublished=>Failure.SqlDiagnosticPublished;
    /// <summary>Безопасные категория, связь и возможные последствия, как у остальных ошибок DataAccess.</summary>
    public DatabaseFailureException Failure { get; } = failure;
    /// <summary>Наблюдаемые выходные значения; отсутствие и неизменность не превращаются в выдуманные возвращённые идентификаторы.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
}

/// <summary>Отмена вызывающей стороны с сохранением наблюдений команды без утверждения об откате серверных последствий.</summary>
public sealed class DatabaseNonQueryCanceledException(Guid operationId, bool dispatchAttempted,
    ImmutableArray<DatabaseParameterObservation> outputs, CancellationToken token) :
    OperationCanceledException("Original database nonquery was cancelled.", token)
{
    /// <summary>Безопасная связь отменённого выполнения.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Выполнение драйвера началось; серверные последствия возможны.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
    /// <summary>Наблюдаемые выходные значения до освобождения, без утверждения об успешном RPC.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
}
