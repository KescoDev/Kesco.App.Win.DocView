using System.Collections.Immutable;
using System.Data;
using System.Transactions;
using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor : IOriginalStampSqlExecutor
{
    public Task<object?> ExecuteStampScalarAsync(OriginalStampSqlCommand command, CancellationToken token) => RunStampCommandsAsync([command], false, token);
    public async Task<int> ExecuteStampNonQueryAsync(OriginalStampSqlCommand command, CancellationToken token) =>
        (int)(await RunStampCommandsAsync([command], false, token, scalarResult: false).ConfigureAwait(false))!;
    public async Task ExecuteStampTransactionAsync(ImmutableArray<OriginalStampSqlCommand> commands, CancellationToken token) =>
        _ = await RunStampCommandsAsync(commands, true, token).ConfigureAwait(false);
    private async Task<object?> RunStampCommandsAsync(ImmutableArray<OriginalStampSqlCommand> commands, bool transaction, CancellationToken token, bool scalarResult = true)
    {
        if (commands.IsDefaultOrEmpty || commands.Length > 2 || Transaction.Current is not null) throw new ArgumentException("Invalid original stamp batch.");
        foreach (var statement in commands)
            if (statement is null || string.IsNullOrWhiteSpace(statement.Sql) || statement.Parameters.IsDefault ||
                statement.Parameters.Any(p => p is null || p.Direction != ParameterDirection.Input) ||
                statement.Parameters.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != statement.Parameters.Length ||
                statement.Parameters.Any(p => p.Name.Equals("@Stamp", StringComparison.OrdinalIgnoreCase)) ||
                !statement.Stamp.IsDefault && statement.Stamp.Length is < 54 or > 8 * 1024 * 1024)
                throw new ArgumentException("Invalid original stamp command.");
        using var databaseActivity = await DocView.Application.DatabaseActivity.EnterAsync().ConfigureAwait(false);
        using var outerBudget = DocView.Application.DatabaseAwareDeadline.SuspendForDatabase();
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        Guid operation = Guid.NewGuid(); bool dispatched = false;
        string actualConfiguration = await GetConnectionStringAsync(deadline.Token).ConfigureAwait(false);
        await using var connection = new SqlConnection(actualConfiguration);
        SqlTransaction? batch = null;
        try
        {
            await connection.OpenAsync(deadline.Token).ConfigureAwait(false);
            if (transaction) batch = (SqlTransaction)await connection.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted, deadline.Token).ConfigureAwait(false);
            object? scalar = null;
            foreach (var statement in commands)
            {
                deadline.CancelAfter(TimeSpan.FromSeconds(commandTimeoutSeconds)); // Срок исполнения начинается после открытия или начала, независимо для каждого оператора.
                await using var command = connection.CreateCommand(); command.CommandText = SqlTextFormatting.Format(statement.Sql); command.CommandType = CommandType.Text; ApplyCommandBudget(command, "Stamp.CatalogAdministration"); command.Transaction = batch;
                foreach (var descriptor in statement.Parameters)
                {
                    var parameter = new SqlParameter(descriptor.Name, descriptor.Type) { Value = descriptor.Value };
                    if (descriptor.Size is { } size) parameter.Size = size; command.Parameters.Add(parameter);
                }
                if (!statement.Stamp.IsDefault) command.Parameters.Add(new SqlParameter("@Stamp", SqlDbType.Image) { Value = statement.Stamp.ToArray() });
                deadline.Token.ThrowIfCancellationRequested(); dispatched = true;
                var observation = ObserveCommand("Stamp.CatalogAdministration", command.CommandText, CommandType.Text, command, rawConnection: actualConfiguration);
                try
                {
                    if (transaction || !scalarResult) scalar = await command.ExecuteNonQueryAsync(deadline.Token).ConfigureAwait(false);
                    else scalar = await command.ExecuteScalarAsync(deadline.Token).ConfigureAwait(false);
                    observation?.End(DocView.Application.OperationOutcome.Success, transaction || !scalarResult ? (int?)scalar : null);
                }
                catch (Exception error)
                {
                    observation?.End(token.IsCancellationRequested ? DocView.Application.OperationOutcome.Cancelled : deadline.IsCancellationRequested || error is SqlException { Number: -2 }
                        ? DocView.Application.OperationOutcome.Timeout : DocView.Application.OperationOutcome.Error, error: error);
                    throw;
                }
            }
            if (batch is not null) { deadline.CancelAfter(TimeSpan.FromSeconds(commandTimeoutSeconds)); await batch.CommitAsync(deadline.Token).ConfigureAwait(false); }
            return scalar;
        }
        catch (Exception error)
        {
            if (batch is not null) try { using var rollback = new CancellationTokenSource(TimeSpan.FromSeconds(5)); await batch.RollbackAsync(rollback.Token).ConfigureAwait(false); } catch { }
            if (token.IsCancellationRequested) throw new DatabaseNonQueryCanceledException(operation, dispatched, [], token);
            var kind = deadline.IsCancellationRequested ? DatabaseFailureKind.Timeout : error is SqlException sql ? Classify(sql.Number) : DatabaseFailureKind.Execution;
            bool reported = PublishFailure(error, "Stamp.CatalogAdministration", CommandType.Text, connection.State == ConnectionState.Open, kind == DatabaseFailureKind.Timeout);
            throw new DatabaseFailureException(kind, operation, dispatched) { SqlDiagnosticPublished = reported };
        }
        finally { if (batch is not null) try { await batch.DisposeAsync().ConfigureAwait(false); } catch { /* Очистка не может заменить наблюдаемый результат записи. */ } }
    }
}
