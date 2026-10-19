using System.Collections.Immutable;
using System.Data;
using System.Diagnostics;
using System.Transactions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    /// <inheritdoc />
    public Task<DatabaseNonQueryResult> ExecuteProcedureAsync(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        => ExecuteOriginalNonQueryAsync(operationName, procedureName, parameters, token, CommandType.StoredProcedure);

    /// <inheritdoc />
    public Task<DatabaseNonQueryResult> ExecuteTextAsync(string operationName, string sql,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token)
        => ExecuteOriginalNonQueryAsync(operationName, sql, parameters, token, CommandType.Text);

    private async Task<DatabaseNonQueryResult> ExecuteOriginalNonQueryAsync(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, CancellationToken token, CommandType commandType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationName); ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        if (parameters.IsDefault || parameters.Any(parameter => parameter is null) ||
            parameters.Select(parameter => parameter.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Length)
            throw new ArgumentException("Invalid original procedure parameter descriptors.", nameof(parameters));
        if (Transaction.Current is not null) throw new InvalidOperationException("Original nontransactional RPC cannot enlist in an ambient transaction.");
        token.ThrowIfCancellationRequested();
        procedureName = SqlTextFormatting.Format(procedureName, commandType);
        using var outerBudget = DocView.Application.DatabaseAwareDeadline.SuspendForDatabase();
        using var databaseActivity = await DocView.Application.DatabaseActivity.EnterAsync().ConfigureAwait(false);
        Guid id = Guid.NewGuid(); var watch = Stopwatch.StartNew(); bool dispatched = false, connected = false;
        string outcome = "Failed";
        CommandObservation? observation = null;
        IDisposable? diagnosticScope = null;
        try
        {
            diagnosticScope = logger.BeginScope(new Dictionary<string, object>
            { ["DatabaseOperationId"] = id, ["Query"] = operationName, ["Provider"] = "SqlServer" });
        }
        catch { }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        // The outer owner deliberately outlives the catch blocks so observations are captured before disposal.
        var connection = new SqlConnection();
        var command = connection.CreateCommand();
        try
        {
            string actualConfiguration = await GetConnectionStringAsync(deadline.Token).ConfigureAwait(false);
            connection.ConnectionString = actualConfiguration;
            command.CommandText = procedureName; command.CommandType = commandType;
            ApplyCommandBudget(command, operationName);
            foreach (var descriptor in parameters)
            {
                var parameter = new SqlParameter(descriptor.Name, descriptor.Type)
                { Direction = descriptor.Direction, Value = descriptor.Value };
                if (descriptor.Size is { } size) parameter.Size = size;
                if (descriptor.Precision is { } precision) parameter.Precision = precision;
                if (descriptor.Scale is { } scale) parameter.Scale = scale;
                command.Parameters.Add(parameter);
            }
            try { logger.LogDebug("Original database nonquery started on thread {ThreadId}", Environment.CurrentManagedThreadId); } catch { }
            await DocView.Application.ManagementOperationSpan.RunAsync(management, operationName, "DatabaseOpen", async () => { await connection.OpenAsync(deadline.Token).ConfigureAwait(false); return true; }).ConfigureAwait(false);
            connected = true;
            deadline.CancelAfter(TimeSpan.FromSeconds(commandTimeoutSeconds));
            deadline.Token.ThrowIfCancellationRequested();
            observation = ObserveCommand(operationName, procedureName, commandType, command, rawConnection: actualConfiguration);
            dispatched = true;
            int affected = await command.ExecuteNonQueryAsync(deadline.Token).ConfigureAwait(false);
            // A cancellation that arrives after the driver's confirmed completion must not erase that response.
            var result = new DatabaseNonQueryResult(id, affected, Observe(command));
            observation?.End(DocView.Application.OperationOutcome.Success, affected); outcome = "Completed"; return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = "Cancelled";
            throw new DatabaseNonQueryCanceledException(id, dispatched, Observe(command), token);
        }
        catch (Exception error)
        {
            var kind = error is OperationCanceledException && deadline.IsCancellationRequested ? DatabaseFailureKind.Timeout :
                error is SqlException sqlError ? Classify(sqlError.Number) : DatabaseFailureKind.Execution;
            outcome = kind.ToString();
            observation?.End(token.IsCancellationRequested ? DocView.Application.OperationOutcome.Cancelled : kind == DatabaseFailureKind.Timeout ? DocView.Application.OperationOutcome.Timeout : DocView.Application.OperationOutcome.Error, error: error);
            bool reported=!token.IsCancellationRequested && PublishFailure(error, operationName, commandType, connected, kind == DatabaseFailureKind.Timeout);
            var failure=new DatabaseFailureException(kind,id,dispatched){SqlDiagnosticPublished=reported};
            throw new DatabaseNonQueryException(failure, Observe(command));
        }
        finally
        {
            observation?.End(outcome == "Cancelled" ? DocView.Application.OperationOutcome.Cancelled : outcome == "Timeout" ? DocView.Application.OperationOutcome.Timeout : DocView.Application.OperationOutcome.Error);
            // Cleanup/logging cannot replace a confirmed response or the failed RPC's retained observations.
            foreach (IAsyncDisposable resource in new IAsyncDisposable[] { command, connection })
            {
                try { await resource.DisposeAsync().ConfigureAwait(false); }
                catch (Exception cleanupError)
                {
                    try { logger.LogWarning("Original database nonquery cleanup failed after {ExceptionTypeName}", cleanupError.GetType().Name); } catch { }
                }
            }
            try
            {
                logger.LogInformation("Original database nonquery ended: {Outcome}; dispatch attempted {DispatchAttempted}; elapsed {ElapsedMs} ms",
                outcome, dispatched, watch.ElapsedMilliseconds);
            }
            catch { }
            try { diagnosticScope?.Dispose(); } catch { }
        }
    }

    /// <summary>Копирует скалярные наблюдения, пока команда ещё владеет ими, без преобразования DBNull и доверия начальным идентификаторам.</summary>
    private static ImmutableArray<DatabaseParameterObservation> Observe(SqlCommand? command) => command is null ? [] :
        command.Parameters.Cast<SqlParameter>().Where(parameter => parameter.Direction != ParameterDirection.Input)
            .Select(parameter => new DatabaseParameterObservation(parameter.ParameterName, parameter.Value)).ToImmutableArray();
}
