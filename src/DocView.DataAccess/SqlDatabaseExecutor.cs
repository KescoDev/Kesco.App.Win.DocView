using System.Data;
using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

/// <summary>Central SQL Server connection, ADO.NET/Dapper execution and error boundary for persistence adapters.</summary>
/// <remarks>
/// Immutable and safe to share. Each call owns a pooled connection and buffered result, with asynchronous
/// open/execute/disposal, a finite command timeout and propagated cancellation. No UI context is captured.
/// Connection-per-operation avoids sharing a desktop-wide mutable connection or requiring MARS.
/// SQL Server 2008 R2 query compatibility belongs to the provider; driver interoperability still needs real-server validation.
/// Inspired by Clayzor.Lib.DALC's execution boundary; no source code is copied from that project.
/// </remarks>
public sealed class SqlDatabaseExecutor : IDatabaseExecutor
{
    private readonly string connectionString;
    private readonly ILogger<SqlDatabaseExecutor> logger;
    private readonly int commandTimeoutSeconds;

    /// <summary>Creates an executor; the caller supplies configuration but never logs the connection string.</summary>
    public SqlDatabaseExecutor(string connectionString, ILogger<SqlDatabaseExecutor> logger, int commandTimeoutSeconds = 25)
    {
        if (commandTimeoutSeconds is < 1 or > 120) throw new ArgumentOutOfRangeException(nameof(commandTimeoutSeconds));
        this.connectionString = connectionString;
        this.logger = logger;
        this.commandTimeoutSeconds = commandTimeoutSeconds;
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Guid id = Guid.NewGuid();
        var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["DatabaseOperationId"] = id, ["Query"] = operationName, ["Provider"] = "SqlServer" });
        string outcome = "Failed";
        logger.LogDebug("Database operation started on thread {ThreadId}", Environment.CurrentManagedThreadId);
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new CommandDefinition(sql, parameters, commandTimeout: commandTimeoutSeconds,
                commandType: commandType, cancellationToken: cancellationToken);
            var rows = await connection.QueryAsync<T>(command).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            outcome = "Completed";
            return rows.AsList().AsReadOnly();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (SqlException) when (cancellationToken.IsCancellationRequested)
        {
            outcome = "Cancelled";
            throw new OperationCanceledException(cancellationToken);
        }
        catch (SqlException error)
        {
            var kind = Classify(error.Number);
            outcome = kind.ToString();
            // Do not pass raw exception.Message, SQL, parameters or connection strings to a sink/UI.
            logger.LogError("SQL operation failed: {Kind}, number {Number}, severity {Severity}, state {State}, client {ClientConnectionId}",
                kind, error.Number, error.Class, error.State, error.ClientConnectionId);
            throw new DatabaseFailureException(kind, id);
        }
        finally { logger.LogInformation("Database operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }

    /// <summary>Separates timeout/authentication from transport faults; unknown SQL failures stay execution errors.</summary>
    internal static DatabaseFailureKind Classify(int number) => number switch
    {
        -2 => DatabaseFailureKind.Timeout,
        18456 or 229 or 916 or 4060 => DatabaseFailureKind.AccessDenied,
        2 or 20 or 40 or 53 or 64 or 121 or 233 or 258 or 10053 or 10054 or 10060 or 11001 or 1231 or -1 => DatabaseFailureKind.Unavailable,
        _ => DatabaseFailureKind.Execution
    };
}
