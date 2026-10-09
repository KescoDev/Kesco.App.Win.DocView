using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Uses the existing isolated UNC source to check actual access; no UNC OS calls in the desktop process.</summary>
public sealed class ExternalDirectoryAccess(string executable) : IExternalDirectoryAccess
{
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
    /// <summary>Creates one owned scope, retaining the existing local/remote filesystem safety boundaries.</summary>
    public IIncomingFileSource Open(string path, IncomingFolderKind kind)
        => path.StartsWith("\\\\", StringComparison.Ordinal)
            ? new IsolatedNetworkIncomingFileSource(executable, path, kind, Guid.NewGuid())
            : new DirectoryIncomingFileSource(path, kind, Guid.NewGuid());
}
