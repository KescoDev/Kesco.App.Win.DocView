using DocView.Domain;

namespace DocView.Application;

/// <summary>Optional source folder navigation; file-list and held-read capabilities remain separate.</summary>
public interface IIncomingFolderBrowser
{
    /// <summary>Lists only one bounded immediate-child page, without recursive filesystem traversal.</summary>
    ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? continuation, CancellationToken token);
}
