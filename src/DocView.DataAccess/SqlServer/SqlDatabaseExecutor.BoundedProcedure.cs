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
    public async Task<IReadOnlyList<T>> ReadProcedureAsync<T>(string operationName, string procedureName,
        ImmutableArray<DatabaseProcedureParameter> parameters, int maximumRows, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationName); ArgumentException.ThrowIfNullOrWhiteSpace(procedureName);
        if (maximumRows is < 1 or > 4096) throw new ArgumentOutOfRangeException(nameof(maximumRows));
        if (parameters.IsDefault || parameters.Any(p => p is null || p.Direction != ParameterDirection.Input) ||
            parameters.Select(p => p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != parameters.Length)
            throw new ArgumentException("Invalid original read parameters.");
        if (Transaction.Current is not null) throw new InvalidOperationException("Original read RPC cannot enlist in an ambient transaction.");
        token.ThrowIfCancellationRequested();
        Guid id = Guid.NewGuid(); var watch = Stopwatch.StartNew(); string outcome = "Failed"; IDisposable? scope = null;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(commandTimeoutSeconds));
        var connection = new SqlConnection(connectionString); var command = connection.CreateCommand(); SqlDataReader? reader = null;
        try
        {
            try { scope = logger.BeginScope(new Dictionary<string, object> { ["DatabaseOperationId"] = id, ["Query"] = operationName, ["Provider"] = "SqlServer" }); } catch { }
            command.CommandText = procedureName; command.CommandType = CommandType.StoredProcedure; command.CommandTimeout = commandTimeoutSeconds;
            foreach (var descriptor in parameters)
            {
                var parameter = new SqlParameter(descriptor.Name, descriptor.Type) { Direction = descriptor.Direction, Value = descriptor.Value };
                if (descriptor.Size is { } size) parameter.Size = size;
                if (descriptor.Precision is { } precision) parameter.Precision = precision;
                if (descriptor.Scale is { } scale) parameter.Scale = scale;
                command.Parameters.Add(parameter);
            }
            await connection.OpenAsync(deadline.Token).ConfigureAwait(false);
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
                        // This API permits only read-only RPCs: cancel server work and expose no partial/hidden data.
                        try { command.Cancel(); } catch { }
                        throw new DatabaseResultCapacityException(id);
                    }
                    rows.Add(parse(reader));
                }
            } while (await reader.NextResultAsync(deadline.Token).ConfigureAwait(false));
            if (!mapped) throw new InvalidDataException("Original read result set is missing.");
            deadline.Token.ThrowIfCancellationRequested(); outcome = "Completed"; return rows.AsReadOnly();
        }
        catch (DatabaseResultCapacityException) { outcome = "CapacityExceeded"; throw; }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { outcome = "Cancelled"; throw; }
        catch (Exception error)
        {
            if (token.IsCancellationRequested)
            { outcome = "Cancelled"; throw new OperationCanceledException(token); }
            var kind = deadline.IsCancellationRequested ? DatabaseFailureKind.Timeout :
                error is SqlException sql ? Classify(sql.Number) : DatabaseFailureKind.Execution;
            outcome = kind.ToString();
            try { logger.LogError(error, "Original bounded read failed: {Kind}, type {ExceptionType}", kind, error.GetType().Name); } catch { }
            throw new DatabaseFailureException(kind, id, false);
        }
        finally
        {
            // Cleanup may not replace a completed response, capacity refusal or the original closed failure.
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
