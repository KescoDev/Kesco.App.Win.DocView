using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Использует существующий изолированный источник UNC для проверки фактического доступа; системные вызовы UNC в основном процессе не выполняются.</summary>
public sealed class ExternalDirectoryAccess(string executable) : IExternalDirectoryAccess
{
    /// <summary>Создание может обращаться к удалённым и системным ресурсам, поэтому владелец полной загрузки дерева ожидает его вне потока интерфейса.</summary>
    public Task<IIncomingFileSource> OpenAsync(string path, IncomingFolderKind kind, CancellationToken token)
        => Task.Run(() => { token.ThrowIfCancellationRequested(); return Open(path, kind); }, token);
    /// <inheritdoc />
    public async Task<bool> CanReadAsync(string path, IncomingFolderKind kind, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await using var source = Open(path, kind);
            await ((IIncomingFolderBrowser)source).ReadDirectoriesAsync(null, deadline.Token).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (DeliveryRefusalException error) when (error.Issue == DeliveryIssue.Denied) { throw; }
        catch (UnauthorizedAccessException) { throw new DeliveryRefusalException(DeliveryIssue.Denied); }
        catch (Exception error) when (error is DeliveryRefusalException or IOException or UnauthorizedAccessException or ArgumentException or OperationCanceledException)
        { return false; }
    }
    /// <summary>Создаёт одну собственную область, сохраняя существующие границы безопасной работы с локальной и удалённой файловыми системами.</summary>
    public IIncomingFileSource Open(string path, IncomingFolderKind kind)
        => path.StartsWith("\\\\", StringComparison.Ordinal)
            ? new IsolatedNetworkIncomingFileSource(executable, path, kind, Guid.NewGuid())
            : new DirectoryIncomingFileSource(path, kind, Guid.NewGuid());

    /// <summary>Один рекурсивный поток устаревания метаданных; вызовы UNC остаются у контролируемого вспомогательного процесса.</summary>
    public Task<IIncomingFileSource> OpenScannerWatchAsync(string path, CancellationToken token)
        => Task.Run<IIncomingFileSource>(() =>
        {
            token.ThrowIfCancellationRequested();
            return path.StartsWith("\\\\", StringComparison.Ordinal)
                ? new IsolatedNetworkIncomingFileSource(executable, path, IncomingFolderKind.Scanner, Guid.NewGuid(), recursiveWatch: true)
                : new DirectoryIncomingFileSource(path, IncomingFolderKind.Scanner, Guid.NewGuid(), recursiveWatch: true);
        }, token);
}
