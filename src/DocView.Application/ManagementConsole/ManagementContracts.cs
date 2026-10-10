namespace DocView.Application;

/// <summary>Stable additive protocol for the resident diagnostic host and an independent console observer.</summary>
public static class ManagementProtocol
{
    public const int Version = 1;
    public const int MaximumFrameBytes = 256 * 1024;
    public const int MaximumObservers = 8;
}

public enum ManagementPreset { Brief, Normal, Detailed, All, SqlOnly }
public enum OperationOutcome { Active, Success, Error, Cancelled, Timeout }

/// <summary>Source controlled names and detached safe values only. Never pass documents or provider objects.</summary>
public sealed record ManagementEvent(long Sequence, DateTimeOffset Timestamp, string Level, int EventId,
    string Component, string Operation, Guid? OperationId, string Message,
    IReadOnlyDictionary<string, string> Properties);

/// <summary>Client-side measured command. Parameter metadata must contain names/types only, never values.</summary>
public sealed record SqlCommandObservation(Guid CommandId, Guid? OperationId, string DatabaseKey,
    string Operation, string CommandType, string? SafeCommandText, bool SourceControlledText,
    IReadOnlyDictionary<string, string> ParameterTypes, OperationOutcome Outcome,
    TimeSpan? ClientDuration = null, long? AffectedRows = null, string? SafeError = null);

public sealed record OperationObservation(Guid OperationId, Guid? ParentId, string Operation, string Stage,
    OperationOutcome Outcome, TimeSpan Elapsed, long? Bytes = null, int? Pages = null);

public sealed record CollectorSnapshot(long FileDropped, long WriteFailures, long ObserverDropped,
    bool ShutdownTimedOut, string? SafeLastError);

public sealed record ResidentSnapshot(int ProtocolVersion, int ProcessId, DateTimeOffset StartTime,
    string Version, DateTimeOffset CapturedAt, TimeSpan Uptime, long WorkingSetBytes,
    TimeSpan CpuTime, TimeSpan? UiHeartbeatAge, int? Workers, int? QueuedWork,
    CollectorSnapshot Collector, IReadOnlyList<OperationObservation> ActiveOperations);

/// <summary>Borrowed producer. Diagnostic publication never blocks or reruns business work.</summary>
public interface IManagementDiagnostics
{
    void PublishSql(SqlCommandObservation command);
    void PublishOperation(OperationObservation operation);
    void UiHeartbeat();
    void SetWorkload(int workers, int queuedWork);
}

/// <summary>Owned server lifetime. Console subscribers cannot close this host or its business services.</summary>
public interface IManagementHost : IManagementDiagnostics, IAsyncDisposable
{
    Task StartAsync(CancellationToken token = default);
    ResidentSnapshot Snapshot();
}

/// <summary>Auxiliary entrypoint, dispatched by Program before WPF and single-instance forwarding.</summary>
public interface IManagementConsoleEntryPoint
{
    Task<int> RunAsync(CancellationToken token = default);
}
