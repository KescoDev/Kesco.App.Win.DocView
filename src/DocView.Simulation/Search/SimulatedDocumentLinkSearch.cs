using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Одна уже разрешённая искусственная связь основания и результата; видимость документа остаётся ответственностью тестовых данных.</summary>
public sealed record SimulatedSearchDocumentLink(int BasisId, int ResultId);

/// <summary>Собственные списки смежности для прямого и многоуровневого поиска связей; обход ограничен уникальными узлами графа.</summary>
/// <remarks>Cycles terminate through visited sets. A cycle can include the selected document itself, preserving
/// legacy function reachability. Type filtering also requires the store's explicit authorized document-type facts.</remarks>
internal sealed class SimulatedDocumentLinkSearch
{
    private readonly IReadOnlyDictionary<int, int[]> bases;
    private readonly IReadOnlyDictionary<int, int[]> results;
    /// <summary>Однократно за срок хранилища копирует разрешённые связи в различные неизменные массивы смежности.</summary>
    internal SimulatedDocumentLinkSearch(IEnumerable<SimulatedSearchDocumentLink> links)
    {
        var rows = links.ToArray();
        if (rows.Any(x => x.BasisId <= 0 || x.ResultId <= 0)) throw new ArgumentException("Positive linked document IDs required.", nameof(links));
        bases = rows.GroupBy(x => x.ResultId).ToDictionary(x => x.Key, x => x.Select(row => row.BasisId).Distinct().ToArray());
        results = rows.GroupBy(x => x.BasisId).ToDictionary(x => x.Key, x => x.Select(row => row.ResultId).Distinct().ToArray());
    }
    /// <summary>Определяет включённые направления один раз вне цикла проверки документов.</summary>
    internal HashSet<int> Resolve(DocumentRelationCriterion criterion)
    {
        var selected = new HashSet<int>();
        if (criterion.Bases) selected.UnionWith(Reach(bases, criterion.DocumentId, criterion.AllBases));
        if (criterion.Results) selected.UnionWith(Reach(results, criterion.DocumentId, criterion.AllResults));
        return selected;
    }
    /// <summary>Возвращает непосредственных разрешённых соседей для условия наличия или отсутствия связанного типа.</summary>
    internal IReadOnlyList<int> Neighbors(int documentId, bool basis) => (basis ? bases : results).GetValueOrDefault(documentId) ?? [];
    /// <summary>Итеративное достижение избегает рекурсии и раскрывает каждый достигнутый узел не более одного раза.</summary>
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
