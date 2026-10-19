using DocView.Domain;

namespace DocView.Simulation;

/// <summary>One already-authorized synthetic basis/result relationship; document visibility remains fixture-owned.</summary>
public sealed record SimulatedSearchDocumentLink(int BasisId, int ResultId);

/// <summary>Owned adjacency lists for B08 direct/transitive relation searches; work traversal is bounded by unique graph nodes.</summary>
/// <remarks>Cycles terminate through visited sets. A cycle can include the selected document itself, preserving
/// legacy function reachability. Type filtering also requires the store's explicit authorized document-type facts.</remarks>
internal sealed class SimulatedDocumentLinkSearch
{
    private readonly IReadOnlyDictionary<int, int[]> bases;
    private readonly IReadOnlyDictionary<int, int[]> results;
    /// <summary>Copies authorized links into distinct immutable adjacency arrays once per store lifetime.</summary>
    internal SimulatedDocumentLinkSearch(IEnumerable<SimulatedSearchDocumentLink> links)
    {
        var rows = links.ToArray();
        if (rows.Any(x => x.BasisId <= 0 || x.ResultId <= 0)) throw new ArgumentException("Positive linked document IDs required.", nameof(links));
        bases = rows.GroupBy(x => x.ResultId).ToDictionary(x => x.Key, x => x.Select(row => row.BasisId).Distinct().ToArray());
        results = rows.GroupBy(x => x.BasisId).ToDictionary(x => x.Key, x => x.Select(row => row.ResultId).Distinct().ToArray());
    }
    /// <summary>Resolves enabled directions once, outside the per-document evaluation loop.</summary>
    internal HashSet<int> Resolve(DocumentRelationCriterion criterion)
    {
        var selected = new HashSet<int>();
        if (criterion.Bases) selected.UnionWith(Reach(bases, criterion.DocumentId, criterion.AllBases));
        if (criterion.Results) selected.UnionWith(Reach(results, criterion.DocumentId, criterion.AllResults));
        return selected;
    }
    /// <summary>Returns direct authorized neighbors for a linked-type existence/absence condition.</summary>
    internal IReadOnlyList<int> Neighbors(int documentId, bool basis) => (basis ? bases : results).GetValueOrDefault(documentId) ?? [];
    /// <summary>Iterative reachability avoids recursion and expands each reached node at most once.</summary>
    private static HashSet<int> Reach(IReadOnlyDictionary<int, int[]> graph, int start, bool recursive)
    {
        var reached = (graph.GetValueOrDefault(start) ?? []).ToHashSet();
        if (!recursive) return reached;
        var pending = new Queue<int>(reached);
        while (pending.TryDequeue(out int node))
            foreach (int next in graph.GetValueOrDefault(node) ?? [])
                if (reached.Add(next)) pending.Enqueue(next);
        return reached;
    }
}
