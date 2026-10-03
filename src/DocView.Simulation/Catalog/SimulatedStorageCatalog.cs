using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Synthetic storage catalog entry with inclusive tree coordinates matching a valid legacy nested-set tree.</summary>
public sealed record SimulatedStorage(int Id, int Left, int Right);

/// <summary>Owned synthetic catalog for storage searches; no database authorization or catalog repair is simulated.</summary>
internal sealed class SimulatedStorageCatalog
{
    private readonly IReadOnlyDictionary<int,SimulatedStorage> nodes;
    /// <summary>Copies immutable facts and rejects invalid identities/intervals or duplicate identities.</summary>
    internal SimulatedStorageCatalog(IEnumerable<SimulatedStorage> source)
    {
        nodes = source.ToDictionary(x => x.Id);
        if (nodes.Values.Any(x => x.Id <= 0 || x.Left <= 0 || x.Right <= x.Left))
            throw new ArgumentException("Invalid synthetic storage interval.", nameof(source));
    }
    /// <summary>Resolves a nonzero positive selection once per query; missing descendant roots yield no IDs.</summary>
    internal HashSet<int> Resolve(ImageStorageCriterion criterion)
    {
        if (!criterion.Descendants) return [criterion.StorageId];
        return nodes.TryGetValue(criterion.StorageId, out var root)
            ? nodes.Values.Where(x => root.Left <= x.Left && x.Right <= root.Right).Select(x => x.Id).ToHashSet()
            : [];
    }
}
