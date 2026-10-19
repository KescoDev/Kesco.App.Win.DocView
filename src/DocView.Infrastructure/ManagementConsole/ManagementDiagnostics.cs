using System.Diagnostics;
using System.Text.RegularExpressions;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Граница типизированного отправителя с ограниченным состоянием операции и общим безопасным файловым журналом.</summary>
public sealed class ManagementDiagnostics(JsonFileLoggerProvider provider, ILogger logger, TimeProvider? time = null) : IManagementDiagnostics
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    private readonly object gate = new();
    private readonly Dictionary<Guid, OperationObservation> active = new();
    private readonly Dictionary<Guid, long> observedAt = new();
    private long? heartbeat;
    private int? workers, queued;
    private static readonly Regex Name = new(@"\A[A-Za-z0-9_.\[\]-]{1,160}\z", RegexOptions.NonBacktracking);
    /// <inheritdoc />
    public void UiHeartbeat() { lock (gate) heartbeat = clock.GetTimestamp(); }
    /// <inheritdoc />
    public void SetWorkload(int workers, int queuedWork)
    { if (workers < 0 || queuedWork < 0) return; lock (gate) { this.workers = workers; queued = queuedWork; } }
    /// <inheritdoc />
    public void PublishOperation(OperationObservation operation)
    {
        if (!Name.IsMatch(operation.Operation) || !Name.IsMatch(operation.Stage) || operation.Elapsed < TimeSpan.Zero) return;
        lock (gate)
        {
            if (operation.Outcome == OperationOutcome.Active)
            { if (active.Count < 1024 || active.ContainsKey(operation.OperationId)) { active[operation.OperationId] = operation; observedAt[operation.OperationId] = clock.GetTimestamp(); } }
            else { active.Remove(operation.OperationId); observedAt.Remove(operation.OperationId); }
        }
        logger.Log(operation.Outcome is OperationOutcome.Error or OperationOutcome.Timeout ? LogLevel.Error : LogLevel.Information, new EventId(3100, "OperationObservation"),
            "Operation {Operation} {OperationId} parent {ParentId}, stage {Stage}, outcome {Outcome}, elapsed {ElapsedMs}, bytes {Bytes}, pages {Pages}",
            operation.Operation, operation.OperationId, operation.ParentId, operation.Stage, operation.Outcome,
            operation.Elapsed.TotalMilliseconds, operation.Bytes, operation.Pages);
    }
    /// <inheritdoc />
    public void PublishSql(SqlCommandObservation command)
    {
        if (command.DatabaseKey is not ("DS_doc" or "DS_user" or "DS_person" or "DS_buh") ||
            !Name.IsMatch(command.Operation) || command.CommandType is not ("Text" or "StoredProcedure")) return;
        string text = SafeSql(command);
        logger.Log(command.Outcome is OperationOutcome.Error or OperationOutcome.Timeout ? LogLevel.Error : LogLevel.Information, new EventId(3101, "SqlCommandObservation"),
            "SQL {DatabaseKey} {Operation} {CommandId} {OperationId}, {CommandType}; connection {ConnectionIdentity} {ConnectionStatus} {ConnectionServer} {ConnectionDatabase} {ConnectionString}; {Outcome}, client {ElapsedMs} ms, rows {RowCount}; started {StartTick} {Frequency}; SQL: {SafeCommand}; metadata {TypeMetadata}, error {DiagnosticReason}; parameters {ParameterValues}",
            command.DatabaseKey, command.Operation, command.CommandId, command.OperationId, command.CommandType,
            command.Connection?.Id, command.Connection?.Status ?? "NotProvided",
            new ConsoleDiagnosticValue(command.Connection?.Server ?? "[NOT_INSTRUMENTED]", "[RAW_UNAVAILABLE]"),
            new ConsoleDiagnosticValue(command.Connection?.Database ?? "[NOT_INSTRUMENTED]", "[RAW_UNAVAILABLE]"),
            new ConsoleDiagnosticValue(command.Connection?.Raw ?? "[NOT_INSTRUMENTED]", "[REDACTED]"),
            command.Outcome, command.ClientDuration?.TotalMilliseconds, command.AffectedRows, command.StartTick, command.Frequency,
            new ConsoleDiagnosticValue(command.RawCommandText ?? command.SafeCommandText ?? "[NOT_INSTRUMENTED]", text),
            string.Join(", ", command.ParameterTypes.Take(64).Where(x => Name.IsMatch(x.Key.TrimStart('@')) && Name.IsMatch(x.Value))
                .Select(x => x.Key + ":" + x.Value)), new ConsoleDiagnosticValue(command.RawError ?? command.SafeError ?? "", DiagnosticText.Protect(command.SafeError)),
                new ConsoleDiagnosticValue(command.ParameterValues is { } values ? string.Join("; ", values.Take(64).Select(x => x.Key
                    + (command.ParameterDirections is { } directions && directions.TryGetValue(x.Key, out string? direction) ? " (" + direction + ")" : "")
                    + "=" + x.Value)) : "[NOT_INSTRUMENTED]", "[REDACTED]"));
    }
    private static string SafeSql(SqlCommandObservation command)
    {
        if (string.IsNullOrWhiteSpace(command.SafeCommandText)) return "[TEXT_UNAVAILABLE]";
        if (command.CommandType == "StoredProcedure") return Name.IsMatch(command.SafeCommandText) ? command.SafeCommandText : "[TEXT_UNAVAILABLE]";
        if (!command.SourceControlledText) return "[TEXT_UNAVAILABLE_DYNAMIC]";
        // Допускаются только проверенные шаблоны под управлением версий. Значения остаются параметризованными.
        return DiagnosticText.Protect(command.SafeCommandText);
    }
    /// <summary>Счётчики процесса измеряются только по запросу; неизвестные показатели отправителя сохраняют null.</summary>
    public ResidentSnapshot Snapshot()
    {
        using var process = Process.GetCurrentProcess();
        lock (gate) return new(ManagementProtocol.Version, process.Id, process.StartTime.ToUniversalTime(),
            typeof(ManagementDiagnostics).Assembly.GetName().Version?.ToString() ?? "unknown", clock.GetUtcNow(),
            clock.GetUtcNow() - process.StartTime.ToUniversalTime(), process.WorkingSet64, process.TotalProcessorTime,
            heartbeat is { } stamp ? clock.GetElapsedTime(stamp) : null, workers, queued,
            new(provider.DroppedCount - provider.ConsoleDroppedCount, provider.WriteFailureCount, provider.RawDiagnostics.Retired,
                provider.ShutdownTimedOut, provider.LastWriteError), active.Values.Take(32).Select(item => item with { Elapsed = item.Elapsed + clock.GetElapsedTime(observedAt[item.OperationId]) }).ToArray(), active.Count, active.Count > 32);
    }
}
