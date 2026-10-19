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

/// <summary>Detached live-console values plus a protected projection for file/export. Never pass provider objects.</summary>
public sealed record ManagementEvent(long Sequence, DateTimeOffset Timestamp, string Level, int EventId,
    string Component, string Operation, Guid? OperationId, string Message,
    IReadOnlyDictionary<string, string> Properties, ManagementEvent? ProtectedProjection = null, bool Readback = false);

/// <summary>Client-side measured command. Raw fields are live-console only; safe template and type metadata serve file/export.</summary>
public sealed record SqlCommandObservation(Guid CommandId, Guid? OperationId, string DatabaseKey,
    string Operation, string CommandType, string? SafeCommandText, bool SourceControlledText,
    IReadOnlyDictionary<string, string> ParameterTypes, OperationOutcome Outcome,
    TimeSpan? ClientDuration = null, long? AffectedRows = null, string? SafeError = null,
    string? RawCommandText = null, IReadOnlyDictionary<string, string>? ParameterValues = null,
    string? RawError = null, IReadOnlyDictionary<string, string>? ParameterDirections = null,
    SqlConnectionObservation? Connection = null, long? StartTick = null, long? Frequency = null);

/// <summary>Actual command-time configuration. Raw/server/database are live-only; Id is opaque in files/settings.</summary>
public sealed record SqlConnectionObservation(Guid? Id, string Status, string Server = "", string Database = "", string? Raw = null);

public sealed record OperationObservation(Guid OperationId, Guid? ParentId, string Operation, string Stage,
    OperationOutcome Outcome, TimeSpan Elapsed, long? Bytes = null, int? Pages = null);

public sealed record CollectorSnapshot(long FileDropped, long WriteFailures, long ObserverDropped,
    bool ShutdownTimedOut, string? SafeLastError);

public sealed record ResidentSnapshot(int ProtocolVersion, int ProcessId, DateTimeOffset StartTime,
    string Version, DateTimeOffset CapturedAt, TimeSpan Uptime, long WorkingSetBytes,
    TimeSpan CpuTime, TimeSpan? UiHeartbeatAge, int? Workers, int? QueuedWork,
    CollectorSnapshot Collector, IReadOnlyList<OperationObservation> ActiveOperations,
    int? ActiveOperationCount = null, bool ActiveOperationsTruncated = false);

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

/// <summary>Private observer entrypoint. Public --console starts ordinary WPF plus this separate observer;
/// only the internal observer process bypasses WPF and single-instance forwarding.</summary>
public interface IManagementConsoleEntryPoint
{
    Task<int> RunAsync(CancellationToken token = default);
}
