using DocView.Domain;

namespace DocView.Application;

/// <summary>Source PersonBlock recent suggestions, visible-name lookup and explicit recent-use side effect.</summary>
/// <remarks>The full external PersonDialog is a separate interaction. Reads never mutate recents; Remember is
/// called only after explicit choice, even if the parent criterion is later cancelled. Providers enforce actual
/// operator identity and access. Unknown write outcome must surface and is never automatically retried.</remarks>
public interface ISearchPersonDirectory
{
    /// <summary>Pages only the actual operator's recent persons using source word-prefix matching.</summary>
    Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token);
    /// <summary>Resolves at most 100 visible selected IDs through the authorized person directory, not only recents.</summary>
    Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token);
    /// <summary>Records one explicit choice in an owned transaction; true is committed current recent membership, false means unavailable.</summary>
    Task<bool> RememberSearchPersonAsync(int id, CancellationToken token);
}
