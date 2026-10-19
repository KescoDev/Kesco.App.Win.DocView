using System.Collections.Immutable;
using System.Data;
using System.Diagnostics;
using System.Transactions;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging;

namespace DocView.DataAccess;

public sealed partial class SqlDatabaseExecutor
{
    /// <inheritdoc />
    public Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token)
        => ReadOriginalRowsAsync<T>(operationName, procedureName, parameters, maximumRows, false, token);

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> ReadCatalogProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token)
    {
        if (procedureName is not ("sp_TreeSubNodes" or "sp_DocsList")) throw new ArgumentException("Not an original catalog metadata procedure.", nameof(procedureName));
        return ReadOriginalRowsAsync<T>(operationName, procedureName, parameters, maximumRows, true, token);
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token)
        => ReadOriginalRowsAsync<T>("Save.Native.ArchiveDiscovery", "sp_АрхивыИзображенийЛокальные", [], maximumRows, false, token, true);

    /// <summary>Владеет ограниченными ресурсами метаданных; неопределённость инициализации каталога отличается от RPC только для чтения.</summary>
    private async Task<IReadOnlyList<T>> ReadOriginalRowsAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, bool catalogSettingsEffects, CancellationToken token,
        bool archiveReplicationEffects = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationName); ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        if (maximumRows is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumRows));
        if (parameters.IsDefault || parameters.Any(p => p is null || p.Direction != ParameterDirection.Input) ||
            parameters.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Length)
            throw new ArgumentException("Invalid original read parameters.");
        if (Transaction.Current is not null) throw new InvalidOperationException("Original read RPC cannot enlist in an ambient transaction.");
        token.ThrowIfCancellationRequested();
        using var outerBudget = DocView.Application.DatabaseAwareDeadline.SuspendForDatabase();
        using var databaseActivity = await DocView.Application.DatabaseActivity.EnterAsync().ConfigureAwait(false);
        Guid id = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed"; IDisposable? scope = null; bool dispatchAttempted = false, connected = false;
        CommandObservation? observation = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        var connection = new SqlConnection(); var command = connection.CreateCommand(); SqlDataReader? reader = null;
        try
        {
            string actualConfiguration = await GetConnectionStringAsync(deadline.Token).ConfigureAwait(false);
            connection.ConnectionString = actualConfiguration;
            try { scope = logger.BeginScope(new Dictionary<string, object> { ["DatabaseOperationId"] = id, ["Query"] = operationName, ["Provider"] = "SqlServer" }); } catch { }
            command.CommandText = procedureName; command.CommandType = CommandType.StoredProcedure; ApplyCommandBudget(command, operationName);
            foreach (var descriptor in parameters)
            {
                var parameter = new SqlParameter(descriptor.Name, descriptor.Type) { Direction = descriptor.Direction, Value = descriptor.Value };
                if (descriptor.Size is { } size) parameter.Size = size;
                if (descriptor.Precision is { } precision) parameter.Precision = precision;
                if (descriptor.Scale is { } scale) parameter.Scale = scale;
                command.Parameters.Add(parameter);
            }
            await DocView.Application.ManagementOperationSpan.RunAsync(management, operationName, "DatabaseOpen", async () => { await connection.OpenAsync(deadline.Token).ConfigureAwait(false); return true; }).ConfigureAwait(false);
            connected = true;
            deadline.CancelAfter(TimeSpan.FromSeconds(commandTimeoutSeconds));
            observation = ObserveCommand(operationName, procedureName, CommandType.StoredProcedure, command, rawConnection: actualConfiguration);
            dispatchAttempted = true;
            reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, deadline.Token).ConfigureAwait(false);
            var rows = new List<T>(Math.Min(maximumRows, 128)); bool mapped = false;
            do
            {
                if (reader.FieldCount == 0) continue;
                if (mapped) throw new InvalidDataException("Original read returned additional result sets.");
                mapped = true; var parse = reader.GetRowParser<T>();
                while (await reader.ReadAsync(deadline.Token).ConfigureAwait(false))
                {
                    if (rows.Count == maximumRows)
                    {
                        // Останавливаем чрезмерные метаданные без показа частичных строк; исходные изменения настроек каталога могут сохраниться.
                        try { command.Cancel(); } catch { }
                        if (archiveReplicationEffects) throw new DatabaseArchiveDiscoveryCapacityException(id);
                        throw new DatabaseResultCapacityException(id, catalogSettingsEffects);
                    }
                    rows.Add(parse(reader));
                }
            } while (await reader.NextResultAsync(deadline.Token).ConfigureAwait(false));
            if (!mapped && !catalogSettingsEffects) throw new InvalidDataException("Original read result set is missing.");
            deadline.Token.ThrowIfCancellationRequested(); observation?.End(DocView.Application.OperationOutcome.Success, rows.Count); outcome = "Completed"; return rows.AsReadOnly();
        }
        catch (DatabaseResultCapacityException) { outcome = "CapacityExceeded"; throw; }
        catch (DatabaseArchiveDiscoveryCapacityException) { outcome = "CapacityExceeded"; throw; }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            outcome = "Cancelled";
            if (archiveReplicationEffects) throw new DatabaseArchiveDiscoveryCanceledException(id, dispatchAttempted, token);
            if (catalogSettingsEffects) throw new DatabaseCatalogReadCanceledException(id, dispatchAttempted, token);
            throw;
        }
        catch (Exception error)
        {
            if (token.IsCancellationRequested)
            {
                outcome = "Cancelled";
                if (archiveReplicationEffects) throw new DatabaseArchiveDiscoveryCanceledException(id, dispatchAttempted, token);
                if (catalogSettingsEffects) throw new DatabaseCatalogReadCanceledException(id, dispatchAttempted, token);
                throw new OperationCanceledException(token);
            }
            var kind = deadline.IsCancellationRequested ? DatabaseFailureKind.Timeout :
                error is SqlException sql ? Classify(sql.Number) : DatabaseFailureKind.Execution;
            outcome = kind.ToString();
            observation?.End(kind == DatabaseFailureKind.Timeout ? DocView.Application.OperationOutcome.Timeout : DocView.Application.OperationOutcome.Error, error: error);
            bool reported=PublishFailure(error, operationName, CommandType.StoredProcedure, connected, kind == DatabaseFailureKind.Timeout);
            throw new DatabaseFailureException(kind, id, (catalogSettingsEffects || archiveReplicationEffects) && dispatchAttempted){SqlDiagnosticPublished=reported};
        }
        finally
        {
            observation?.End(outcome == "Cancelled" ? DocView.Application.OperationOutcome.Cancelled : outcome == "Timeout" ? DocView.Application.OperationOutcome.Timeout : DocView.Application.OperationOutcome.Error);
            // Очистка не может заменить завершённый ответ, отказ по вместимости или исходную окончательную ошибку.
            foreach (IAsyncDisposable? resource in new IAsyncDisposable?[] { reader, command, connection })
            {
                if (resource is null) continue;
                try { await resource.DisposeAsync().ConfigureAwait(false); }
                catch (Exception error) { try { logger.LogWarning("Original bounded read cleanup failed: {ExceptionType}", error.GetType().Name); } catch { } }
            }
            try { logger.LogInformation("Original bounded read ended: {Outcome}; elapsed {ElapsedMs} ms", outcome, watch.ElapsedMilliseconds); } catch { }
            try { scope?.Dispose(); } catch { }
        }
    }
}
