using DocView.Application;
using DocView.Domain;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Ограниченный локальный публикатор Windows; копирует только готовые закреплённые артефакты в исключительное промежуточное хранение, затем переименовывает без перезаписи.</summary>
/// <remarks>Not wired to production UI/SQL. Trusted composition must confirm an unsynced fixed local directory.
/// No UNC/cloud/crash durability/batch atomicity is claimed. All admitted jobs are owned and drained; metadata
/// calls run off the submitting context. Unresolved leases retain their budgets until explicit recovery.</remarks>
public sealed partial class LocalDiskOutputPublisher : IDiskOutputPublisher, IAsyncDisposable
{
    private readonly object sync = new();
    private readonly BoundedDiskOutputExecutor executor;
    private readonly LocalDiskOutputLimits limits;
    private readonly Func<LocalDiskOutputStep, LocalDiskOutputHookContext, CancellationToken, ValueTask>? hook;
    private readonly Dictionary<Guid, Registration> registrations = [];
    private readonly HashSet<DestinationLease> leases = [];
    private bool closing;
    private long reservedBytes;
    private readonly ILogger logger;

    /// <summary>Проверяет все синхронные параметры до создания собственных циклов; необязательные тестовые обработчики не журналируют технический контекст.</summary>
    /// <remarks>A rejected constructor creates no asynchronous lifetime for a caller that cannot dispose it.
    /// Test options can only shorten the default job deadline and observe this instance's worker lifecycle.</remarks>
    public LocalDiskOutputPublisher(LocalDiskOutputLimits? limits = null,
        Func<LocalDiskOutputStep, LocalDiskOutputHookContext, CancellationToken, ValueTask>? faultHook = null,
        LocalDiskOutputTestOptions? testOptions = null, ILogger? logger = null)
    {
        this.limits = limits ?? new(); this.limits.Validate(); hook = faultHook;
        this.logger = logger ?? NullLogger.Instance;
        testOptions?.Validate();
        executor = new(testOptions);
    }

    /// <summary>Регистрирует явно доверенный несинхронизируемый локальный каталог без раскрытия пути слою приложения.</summary>
    /// <remarks>Validation and filesystem observations run on the owned executor; no directory is created or deleted.
    /// Caller owns the returned lifetime. UNC/network/removable/reparse locations and unknown capability are refused.</remarks>
    public Task<LocalDiskOutputRegistration> RegisterDestinationAsync(string directory, bool confirmedUnsyncedLocal,
        CancellationToken cancellationToken = default) => executor.RunAsync<LocalDiskOutputRegistration>(token =>
    {
        token.ThrowIfCancellationRequested();
        if (!confirmedUnsyncedLocal || !SupportedDirectory(directory))
            throw new DiskOutputFilesystemException(DiskOutputIssue.DestinationUnavailable);
        var path = Path.GetFullPath(directory);
        lock (sync)
        {
            if (closing) throw new DiskOutputFilesystemException(DiskOutputIssue.DestinationUnavailable);
            if (registrations.Count >= limits.Registrations) throw new DiskOutputFilesystemException(DiskOutputIssue.CapacityExceeded);
            var id = Guid.NewGuid();
            registrations.Add(id, new(id, path));
            return ValueTask.FromResult(new LocalDiskOutputRegistration(this, new(id)));
        }
    }, cancellationToken);

    /// <inheritdoc />
    public async ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>> PrepareAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken)
    {
        try
        {
            return await executor.RunAsync<DiskOutputPreparation<IDiskOutputDestinationLease>>(token =>
            {
                token.ThrowIfCancellationRequested();
                if (preparation is null || preparation.Request is null || preparation.Item is null ||
                    !preparation.Request.Plan.Items.Contains(preparation.Item))
                    return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.ProtocolViolation));
                lock (sync)
                {
                    if (closing || !registrations.TryGetValue(preparation.Request.Destination.RegistrationId, out var registration) || registration.Closed)
                        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.DestinationUnavailable));
                    if (!ValidName(preparation.Item.LogicalFileName, registration.Path))
                        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.UnsupportedName));
                    if (leases.Count >= limits.ActiveLeases)
                        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.CapacityExceeded));
                    if (leases.Any(value => value.Preparation.Request.OperationId == preparation.Request.OperationId &&
                        value.Preparation.Item.ReviewedFacts.ItemId == preparation.Item.ReviewedFacts.ItemId))
                        return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(DiskOutputIssue.ProtocolViolation));
                    var lease = new DestinationLease(this, registration, preparation);
                    leases.Add(lease); registration.Holds++;
                    return ValueTask.FromResult(DiskOutputPreparation<IDiskOutputDestinationLease>.Completed(lease));
                }
            }, cancellationToken).ConfigureAwait(false);
        }
        catch (DiskOutputFilesystemException error) { return DiskOutputPreparation<IDiskOutputDestinationLease>.Refused(error.Issue); }
    }

    /// <summary>Счётчики из замкнутого набора для проверок ограниченных ресурсов и отчётов производительности без чувствительных данных.</summary>
    public LocalDiskOutputCounters Counters
    {
        get
        {
            lock (sync) return new(registrations.Count, leases.Count, reservedBytes, executor.Admitted,
                leases.Count(lease => lease.HasStaging), leases.Count(lease => lease.Uncertain));
        }
    }

    internal async Task CloseRegistrationAsync(DiskOutputDestination destination)
    {
        Task wait;
        lock (sync)
        {
            if (!registrations.TryGetValue(destination.RegistrationId, out var registration)) return;
            registration.Closed = true;
            if (registration.Holds == 0) { registrations.Remove(registration.Id); registration.Drained.TrySetResult(); }
            wait = registration.Drained.Task;
        }
        try { await wait.WaitAsync(TimeSpan.FromSeconds(30)).ConfigureAwait(false); }
        catch (TimeoutException) { throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired); }
    }

    private bool ReserveBytes(long length)
    {
        lock (sync)
        {
            if (length <= 0 || length > limits.ArtifactBytes || length > limits.StagingBytes - reservedBytes) return false;
            reservedBytes += length; return true;
        }
    }
    private void Released(DestinationLease lease, long reserved)
    {
        lock (sync)
        {
            if (!leases.Remove(lease)) return;
            reservedBytes -= reserved;
            var registration = lease.Registration;
            registration.Holds--;
            if (registration.Closed && registration.Holds == 0)
            { registrations.Remove(registration.Id); registration.Drained.TrySetResult(); }
        }
    }

    /// <summary>Закрывает допуск и дожидается заданий, отклоняя освобождение, пока переданные заимствования ещё требуют владельца.</summary>
    /// <remarks>CleanupRequired throws a safe exception and preserves the executor for explicit lease cleanup/reconciliation.
    /// No active source/target is forcibly disposed or forgotten. Close/recover workflows first, then registrations
    /// and publisher. A second disposal after recovery drains the remaining jobs under their finite native deadline.</remarks>
    public async ValueTask DisposeAsync()
    {
        lock (sync)
        {
            closing = true;
            foreach (var registration in registrations.Values) registration.Closed = true;
            foreach (var id in registrations.Where(pair => pair.Value.Holds == 0).Select(pair => pair.Key).ToArray())
            { registrations[id].Drained.TrySetResult(); registrations.Remove(id); }
            if (leases.Count != 0) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
        }
        await executor.DisposeAsync().ConfigureAwait(false);
    }

    private ValueTask HookAsync(LocalDiskOutputStep step, DestinationLease lease, CancellationToken token, long copied = 0, int probe = 0) =>
        hook?.Invoke(step, new(lease.Preparation, lease.StagingPath, lease.CandidatePath, copied, probe), token) ?? ValueTask.CompletedTask;


    private sealed class Registration(Guid id, string path)
    {
        internal Guid Id { get; } = id;
        internal string Path { get; } = path;
        internal bool Closed;
        internal int Holds;
        internal TaskCompletionSource Drained { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private static bool SupportedDirectory(string directory)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || !Path.IsPathFullyQualified(directory) || directory.StartsWith(@"\\", StringComparison.Ordinal)) return false;
            var path = Path.GetFullPath(directory);
            if (!Directory.Exists(path) || path.Length > 200 || new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed) return false;
            for (var current = new DirectoryInfo(path); current is not null; current = current.Parent)
                if ((current.Attributes & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0) return false;
            return true;
        }
        catch (Exception) { return false; }
    }

    /// <summary>Осторожная проверка допустимости адаптера Windows; запрошенное логическое имя допустимого плана не меняется.</summary>
    private static bool ValidName(string? name, string directory)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 255 || name.EndsWith('.') || name.EndsWith(' ') ||
            name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || Path.Combine(directory, name).Length > 240) return false;
        var stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        if (stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return false;
        return !(stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) || stem.StartsWith("LPT", StringComparison.Ordinal)) &&
            (stem[3] is >= '1' and <= '9' or '¹' or '²' or '³'));
    }

    private static DiskOutputIssue Classify(Exception error) => error switch
    {
        DiskOutputFilesystemException typed => typed.Issue,
        UnauthorizedAccessException => DiskOutputIssue.AccessDenied,
        DirectoryNotFoundException or FileNotFoundException => DiskOutputIssue.DestinationUnavailable,
        IOException when (error.HResult & 0xffff) is 32 or 33 => DiskOutputIssue.Locked,
        IOException when (error.HResult & 0xffff) is 112 or 39 => DiskOutputIssue.DiskFull,
        _ => DiskOutputIssue.DependencyFailure
    };

    /// <summary>Фиксирует фактическую причину ОС до преобразования в замкнутый результат; только постоянные коды фаз и непрозрачные идентификаторы операции и элемента.</summary>
    private void FileFailure(DiskOutputPreparationRequest preparation, string step, Exception error)
    {
        try
        {
            logger.Log(error is OperationCanceledException or DiskOutputFilesystemException ? LogLevel.Warning : LogLevel.Error,
                new EventId(2425, "DiskPublicationFileFailure"), error,
                "Disk publication {OperationId} item {ItemId} failed at {Step} with {IssueCode}",
                preparation.Request.OperationId, preparation.Item.ReviewedFacts.ItemId, step, Classify(error));
        }
        catch { /* Диагностика не меняет подтверждение публикации и владение очисткой. */ }
    }
}
