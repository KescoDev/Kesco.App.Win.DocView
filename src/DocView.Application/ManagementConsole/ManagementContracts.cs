namespace DocView.Application;

/// <summary>Постоянный расширяемый протокол резидентного диагностического узла и независимого наблюдателя консоли.</summary>
public static class ManagementProtocol
{
    public const int Version = 1;
    public const int MaximumFrameBytes = 256 * 1024;
    public const int MaximumObservers = 8;
}

public enum ManagementPreset { Brief, Normal, Detailed, All, SqlOnly }
public enum OperationOutcome { Active, Success, Error, Cancelled, Timeout }

/// <summary>Отделённые значения текущей консоли и защищённое представление для файла или экспорта. Объекты поставщика не передаются.</summary>
public sealed record ManagementEvent(long Sequence, DateTimeOffset Timestamp, string Level, int EventId,
    string Component, string Operation, Guid? OperationId, string Message,
    IReadOnlyDictionary<string, string> Properties, ManagementEvent? ProtectedProjection = null, bool Readback = false);

/// <summary>Команда с клиентским замером. Исходные поля предназначены только для текущей консоли; безопасный шаблон и метаданные типов — для файла и экспорта.</summary>
public sealed record SqlCommandObservation(Guid CommandId, Guid? OperationId, string DatabaseKey,
    string Operation, string CommandType, string? SafeCommandText, bool SourceControlledText,
    IReadOnlyDictionary<string, string> ParameterTypes, OperationOutcome Outcome,
    TimeSpan? ClientDuration = null, long? AffectedRows = null, string? SafeError = null,
    string? RawCommandText = null, IReadOnlyDictionary<string, string>? ParameterValues = null,
    string? RawError = null, IReadOnlyDictionary<string, string>? ParameterDirections = null,
    SqlConnectionObservation? Connection = null, long? StartTick = null, long? Frequency = null);

/// <summary>Фактическая конфигурация во время команды. Исходные значения, сервер и БД доступны только в текущем наблюдении; Id непрозрачен в файлах и настройках.</summary>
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

/// <summary>Заимствованный отправитель; публикация диагностики не блокирует и не повторяет предметную работу.</summary>
public interface IManagementDiagnostics
{
    void PublishSql(SqlCommandObservation command);
    void PublishOperation(OperationObservation operation);
    void UiHeartbeat();
    void SetWorkload(int workers, int queuedWork);
}

/// <summary>Управляемый срок жизни сервера. Подписчики консоли не закрывают узел и его предметные службы.</summary>
public interface IManagementHost : IManagementDiagnostics, IAsyncDisposable
{
    Task StartAsync(CancellationToken token = default);
    ResidentSnapshot Snapshot();
}

/// <summary>Закрытая точка входа наблюдателя. Общедоступный --console запускает обычный WPF и отдельного наблюдателя; только внутренний процесс наблюдателя обходит WPF и передачу единственному экземпляру.</summary>
public interface IManagementConsoleEntryPoint
{
    Task<int> RunAsync(CancellationToken token = default);
}
