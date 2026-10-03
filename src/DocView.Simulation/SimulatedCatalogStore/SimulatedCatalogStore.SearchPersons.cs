using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Explicit person caption and source RL search field; membership in recents is a separate fact.</summary>
public sealed record SimulatedPersonDirectoryEntry(int Id, string Caption, string NameRl);
/// <summary>Source recent-person simulator: exact captured facts, serial recent-use updates and a 200-item LRU cap.</summary>
/// <remarks>Uses the store gate to serialize recent writes against reads. No production trigger/permission claim.
/// A cancelled prepublication operation leaves membership unchanged; caller owns every task and store lifetime.</remarks>
public sealed partial class SimulatedCatalogStore : ISearchPersonDirectory
{
    private IReadOnlyList<SimulatedPersonDirectoryEntry> searchPersonDirectory = [];
    private List<int> recentPersons = [];
    /// <summary>Authorized synthetic person directory, copied at composition time.</summary>
    public IReadOnlyList<SimulatedPersonDirectoryEntry> SearchPersonDirectory
    { get => searchPersonDirectory; init => searchPersonDirectory = Array.AsReadOnly(value.ToArray()); }
    /// <summary>Initial oldest-to-newest history for the simulated current operator, independent of document facts.</summary>
    public IReadOnlyList<int> InitialRecentPersons
    { init => recentPersons = value.Distinct().TakeLast(200).ToList(); }
    /// <inheritdoc />
    public async Task<LookupPage> ReadRecentPersonsAsync(RecentPersonSearch search, PageRequest page, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var rows = searchPersonDirectory.Where(p => recentPersons.Contains(p.Id) && MatchesRecentPerson(p.NameRl, search))
                .OrderBy(p => p.Caption, StringComparer.Ordinal).ThenBy(p => p.Id).Skip(page.Offset).Take(page.Size + 1).Select(p => new LookupEntry(p.Id, p.Caption)).ToArray();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
        finally { gate.Release(); }
    }
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadSearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<LookupEntry>>(searchPersonDirectory.Where(p => ids.Contains(p.Id)).Select(p => new LookupEntry(p.Id, p.Caption)).ToArray()); }
    /// <inheritdoc />
    public async Task<bool> RememberSearchPersonAsync(int id, CancellationToken token)
    {
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            token.ThrowIfCancellationRequested(); if (!searchPersonDirectory.Any(p => p.Id == id)) return false;
            recentPersons.Remove(id); recentPersons.Add(id); if (recentPersons.Count > 200) recentPersons.RemoveAt(0); return true;
        }
        finally { gate.Release(); }
    }
    private static bool MatchesRecentPerson(string name, RecentPersonSearch search) => search.Words.Count > 0 &&
        (name.StartsWith(search.Words[0], StringComparison.OrdinalIgnoreCase) || name.Contains(" " + search.Words[0], StringComparison.OrdinalIgnoreCase)) &&
        search.Words.Skip(1).All(w => name.Contains(" " + w, StringComparison.OrdinalIgnoreCase));
}
