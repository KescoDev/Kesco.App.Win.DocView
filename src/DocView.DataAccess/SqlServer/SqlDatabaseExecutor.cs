using System.Data;
using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;
using DocView.Application;

namespace DocView.DataAccess;

/// <summary>Центральная граница соединения SQL Server, выполнения ADO.NET и Dapper и обработки ошибок адаптеров хранения.</summary>
/// <remarks>
/// Immutable and safe to share. Each call owns a pooled connection and buffered result, with asynchronous
/// open/execute/disposal, a finite command timeout and propagated cancellation. No UI context is captured.
/// Connection-per-operation avoids sharing a desktop-wide mutable connection or requiring MARS.
/// SQL Server 2008 R2 query compatibility belongs to the provider; driver interoperability still needs real-server validation.
/// Inspired by Clayzor.Lib.DALC's execution boundary; no source code is copied from that project.
/// </remarks>
public sealed partial class SqlDatabaseExecutor : ITransactionalDatabaseExecutor, INonTransactionalDatabaseExecutor, INonQueryDatabaseExecutor, ITextNonQueryDatabaseExecutor, IBoundedProcedureQueryExecutor, IOriginalCatalogQueryExecutor, IOriginalArchiveDiscoveryExecutor
{
    private readonly string connectionString;
    private readonly ILogger<SqlDatabaseExecutor> logger;
    private readonly int commandTimeoutSeconds;
    private readonly bool resolveLegacyWorkstation;
    private readonly SemaphoreSlim workstationGate = new(1, 1);
    private string? resolvedConnectionString;
    private readonly ISqlDiagnosticPublisher? diagnostics;
    private readonly string databaseKey;
    private readonly IManagementDiagnostics? management;

    /// <summary>Создаёт исполнитель; вызывающая сторона задаёт конфигурацию, но не журналирует строку соединения.</summary>
    public SqlDatabaseExecutor(string connectionString, ILogger<SqlDatabaseExecutor> logger, int commandTimeoutSeconds = DatabaseAwareDeadline.CommandTimeoutSeconds,
        bool resolveLegacyWorkstation = false, ISqlDiagnosticPublisher? diagnostics = null, string databaseKey = "DS_doc", IManagementDiagnostics? management = null)
    {
        if (commandTimeoutSeconds is < 1 or > 120) throw new ArgumentOutOfRangeException(nameof(commandTimeoutSeconds));
        this.connectionString = connectionString;
        this.logger = logger;
        this.commandTimeoutSeconds = commandTimeoutSeconds;
        this.resolveLegacyWorkstation = resolveLegacyWorkstation;
        if (databaseKey is not ("DS_doc" or "DS_user" or "DS_person" or "DS_buh")) throw new ArgumentOutOfRangeException(nameof(databaseKey));
        this.diagnostics = diagnostics; this.databaseKey = databaseKey; this.management = management;
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> QueryAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        => ExecuteAsync<T>(operationName, sql, parameters, cancellationToken, commandType, false);

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> WriteAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType = CommandType.Text)
        => ExecuteAsync<T>(operationName, sql, parameters, cancellationToken, commandType, true);

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> ExecuteNonAtomicAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken token, CommandType commandType = CommandType.Text)
        => ExecuteAsync<T>(operationName, sql, parameters, token, commandType, false, true);

    /// <summary>Управляет освобождением и откатом необязательной транзакции и сохраняет подтверждённую фиксацию даже при последующей отмене.</summary>
    private async Task<IReadOnlyList<T>> ExecuteAsync<T>(string operationName, string sql, object? parameters,
        CancellationToken cancellationToken, CommandType commandType, bool write, bool nonAtomicWrite = false)
    {
        if (nonAtomicWrite && System.Transactions.Transaction.Current is not null)
            throw new InvalidOperationException("Original autocommit command cannot enlist in an ambient transaction.");
        cancellationToken.ThrowIfCancellationRequested();
        sql = SqlTextFormatting.Format(sql, commandType);
        using var outerBudget = DatabaseAwareDeadline.SuspendForDatabase();
        using var databaseActivity = await DatabaseActivity.EnterAsync().ConfigureAwait(false);
        Guid id = Guid.NewGuid();
        var watch = Stopwatch.StartNew();
        using var scope = logger.BeginScope(new Dictionary<string, object> { ["DatabaseOperationId"] = id, ["Query"] = operationName, ["Provider"] = "SqlServer", ["CommandTimeoutSeconds"] = commandTimeoutSeconds });
        string outcome = "Failed";
        bool committing = false;
        bool connected = false;
        CommandObservation? observation = null;
        logger.LogDebug("Database operation started on thread {ThreadId}", Environment.CurrentManagedThreadId);
        try
        {
            string actualConfiguration = await GetConnectionStringAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = new SqlConnection(actualConfiguration);
            await ManagementOperationSpan.RunAsync(management, operationName, "DatabaseOpen", async () => { await connection.OpenAsync(cancellationToken).ConfigureAwait(false); return true; }).ConfigureAwait(false);
            connected = true;
            await using var transaction = write
                ? (SqlTransaction)await connection.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken).ConfigureAwait(false) : null;
            observation = ObserveCommand(operationName, sql, commandType, parameters, deferred: true, rawConnection: actualConfiguration);
            var command = new CommandDefinition(sql, new ObservedDapperParameters(parameters, observation, actual => ApplyCommandBudget(actual, operationName)), transaction, commandTimeout: commandTimeoutSeconds,
                commandType: commandType, cancellationToken: cancellationToken);
            if (nonAtomicWrite) committing = true; // Любой оператор может зафиксировать изменения; последующая ошибка не доказывает откат.

            var rows = await connection.QueryAsync<T>(command).ConfigureAwait(false);
            var result = rows.AsList().AsReadOnly();
            if (!nonAtomicWrite) cancellationToken.ThrowIfCancellationRequested();
            if (transaction is not null)
            {
                committing = true;
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            }
            observation?.End(OperationOutcome.Success, result.Count);
            outcome = "Completed";
            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (SqlException) when (cancellationToken.IsCancellationRequested && !committing)
        {
            outcome = "Cancelled";
            throw new OperationCanceledException(cancellationToken);
        }
        catch (SqlException error)
        {
            observation?.End(error.Number == -2 ? OperationOutcome.Timeout : OperationOutcome.Error, error: error);
            var kind = Classify(error.Number);
            outcome = kind.ToString();
            bool reported=PublishFailure(error, operationName, commandType, connected);
            throw new DatabaseFailureException(kind, id, committing){SqlDiagnosticPublished=reported};
        }
        finally { observation?.End(outcome == "Cancelled" ? OperationOutcome.Cancelled : outcome == "Timeout" ? OperationOutcome.Timeout : OperationOutcome.Error); logger.LogInformation("Database operation ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); }
    }

    /// <summary>Отделяет превышение времени и ошибки аутентификации от транспортных сбоев; неизвестные ошибки SQL остаются ошибками выполнения.</summary>
    internal static DatabaseFailureKind Classify(int number) => number switch
    {
        -2 => DatabaseFailureKind.Timeout,
        18456 or 229 or 916 or 4060 => DatabaseFailureKind.AccessDenied,
        2 or 20 or 40 or 53 or 64 or 121 or 233 or 258 or 10053 or 10054 or 10060 or 11001 or 1231 or -1 => DatabaseFailureKind.Unavailable,
        _ => DatabaseFailureKind.Execution
    };
}
