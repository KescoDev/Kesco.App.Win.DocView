namespace DocView.DataAccess;

/// <summary>Ограниченное исходное определение локального архива, включая предварительную репликацию под управлением сервера.</summary>
/// <remarks>This is not a read-only RPC. It permits only sp_АрхивыИзображенийЛокальные and never retries,
/// wraps a transaction or returns partial rows. A cancelled, oversized or late failed response can follow
/// replication dispatch; callers must expose uncertainty instead of automatically invoking discovery again.</remarks>
public interface IOriginalArchiveDiscoveryExecutor
{
    /// <summary>Владеет соединением и чтением до исходного завершения; сохраняет пустой список подходящих архивов.</summary>
    Task<IReadOnlyList<T>> DiscoverLocalArchivesAsync<T>(int maximumRows, CancellationToken token);
}

/// <summary>Поиск остановлен без полного результата; исходная репликация могла иметь последствия.</summary>
public sealed class DatabaseArchiveDiscoveryCapacityException(Guid operationId) : Exception("Original archive discovery exceeds client capacity.")
{
    /// <summary>Безопасная связь операции без архивных мест и исходного содержимого строк.</summary>
    public Guid OperationId { get; } = operationId;
}

/// <summary>Отмена сохраняет признак начала исходной отправки поиска; откат не доказывает.</summary>
public sealed class DatabaseArchiveDiscoveryCanceledException(Guid operationId, bool dispatchAttempted, CancellationToken token) :
    OperationCanceledException("Original archive discovery was cancelled.", token)
{
    /// <summary>Безопасная связь операции.</summary>
    public Guid OperationId { get; } = operationId;
    /// <summary>После входа в исходный RPC возможны последствия репликации.</summary>
    public bool DispatchAttempted { get; } = dispatchAttempted;
}
