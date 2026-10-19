using System.Collections.Immutable;
using System.Data;

namespace DocView.DataAccess;

/// <summary>Executes an original stored procedure as a nonquery without introducing a client transaction.</summary>
/// <remarks>Used by source-compatible persistence adapters that need Output/InputOutput/ReturnValue observations.
/// The executor owns the pooled connection and command; callers own the awaited task and immutable descriptors.
/// Calls may overlap, have a finite open/execution deadline and never retry. No SQL wrapper or row projection is
/// substituted for the RPC. Ambient transactions are rejected before opening a connection. Failed execution
/// preserves observed parameter values, which may still equal their initial inputs and do not prove completion.</remarks>
public interface INonQueryDatabaseExecutor : IDatabaseExecutor
{
    /// <summary>Runs one exact RPC and returns affected rows and unconverted output observations after completion.</summary>
    /// <param name="operationName">Stable reviewed diagnostic name; never user content or SQL.</param>
    /// <param name="procedureName">Original stored procedure name owned by the SQL Server persistence adapter.</param>
    /// <param name="parameters">Exact scalar wire descriptors; absent optional parameters remain absent.</param>
    /// <param name="token">Cancellation propagated through connection open and execution.</param>
    /// <exception cref="DatabaseNonQueryException">Execution failed; outputs and dispatch uncertainty remain available.</exception>
    /// <exception cref="DatabaseNonQueryCanceledException">Caller cancelled; observations do not establish rollback.</exception>
    Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token);
}

/// <summary>Immutable scalar ADO.NET parameter description with no implicit Unicode, size or NULL conversion.</summary>
/// <remarks>Only immutable scalar values used by the legacy wrappers are accepted. Null is an explicit SQL NULL,
/// not an omitted parameter. A null Size/Precision/Scale leaves the corresponding SqlParameter property unset,
/// preserving original driver inference. This data is private execution input and must never enter diagnostics.</remarks>
public sealed class DatabaseProcedureParameter
{
    /// <summary>Original named parameter including its @ prefix.</summary>
    public string Name { get; }
    /// <summary>Original SQL Server wire type, independent of the stored procedure's declared conversion.</summary>
    public SqlDbType Type { get; }
    /// <summary>Original direction; InputOutput does not imply that the server returned a changed value.</summary>
    public ParameterDirection Direction { get; }
    /// <summary>Immutable scalar input, including DBNull for explicit SQL NULL.</summary>
    public object Value { get; }
    /// <summary>Explicit size only when the original wrapper sets one; null preserves driver inference.</summary>
    public int? Size { get; }
    /// <summary>Explicit numeric precision, otherwise the driver default remains untouched.</summary>
    public byte? Precision { get; }
    /// <summary>Explicit numeric scale, otherwise the driver default remains untouched.</summary>
    public byte? Scale { get; }

    /// <summary>Captures one original scalar parameter without normalizing its name, type or value.</summary>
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

    /// <summary>Prevents accidental scalar-value disclosure through default object formatting.</summary>
    public override string ToString() => nameof(DatabaseProcedureParameter);
}

/// <summary>Unconverted driver value observed before command disposal, including SQL NULL.</summary>
/// <remarks>Persistence alone interprets it. A value on failure can be an unchanged input, not a new receipt.
/// Output values are sensitive execution data, never diagnostic fields or proof that a file operation succeeded.</remarks>
public sealed class DatabaseParameterObservation(string name, object? value)
{
    /// <summary>Original output parameter name.</summary>
    public string Name { get; } = name;
    /// <summary>Exact driver observation; no trimming, ID coercion or NULL-to-zero mapping.</summary>
    public object? Value { get; } = value;
    /// <summary>Default formatting excludes the observed value.</summary>
    public override string ToString() => nameof(DatabaseParameterObservation);
}

/// <summary>Successful ExecuteNonQuery result; NOCOUNT's affected-row value -1 is not a failed operation.</summary>
public sealed class DatabaseNonQueryResult(Guid operationId, int affectedRows, ImmutableArray<DatabaseParameterObservation> outputs)
{
    /// <summary>Diagnostic correlation created by the executor, without SQL or parameter values.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>Original driver row-count result, unmodified.</summary>
    public int AffectedRows { get; } = affectedRows;
    /// <summary>Output/InputOutput/ReturnValue observations captured after all RPC results were consumed.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
    /// <summary>Default formatting excludes all output values.</summary>
    public override string ToString() => nameof(DatabaseNonQueryResult);
}

/// <summary>Sanitized failed nonquery with observed outputs retained for exact-identity reconciliation.</summary>
/// <remarks>No driver message, connection string, SQL or inner exception escapes the execution boundary.
/// DispatchAttempted is conservative: it is set before entering ExecuteNonQueryAsync, not a confirmed commit.</remarks>
public sealed class DatabaseNonQueryException(DatabaseFailureException failure, ImmutableArray<DatabaseParameterObservation> outputs) :
    Exception("Original database nonquery did not complete."), DocView.Application.ISqlDiagnosticFailure
{
    /// <inheritdoc />
    public bool SqlDiagnosticPublished=>Failure.SqlDiagnosticPublished;
    /// <summary>Safe category/correlation and possible effects, as for other DataAccess failures.</summary>
    public DatabaseFailureException Failure { get; } = failure;
    /// <summary>Observed outputs; absent or unchanged values never become invented returned identities.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
}

/// <summary>Caller cancellation preserving nonquery observations without claiming that server effects were rolled back.</summary>
public sealed class DatabaseNonQueryCanceledException(Guid operationId, bool dispatchAttempted,
    ImmutableArray<DatabaseParameterObservation> outputs, CancellationToken token) :
    OperationCanceledException("Original database nonquery was cancelled.", token)
{
    /// <summary>Safe correlation of the cancelled execution.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>The driver execution was entered; server effects may have occurred.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
    /// <summary>Observed output values before disposal, without a successful-RPC claim.</summary>
    public ImmutableArray<DatabaseParameterObservation> Outputs { get; } = outputs;
}
