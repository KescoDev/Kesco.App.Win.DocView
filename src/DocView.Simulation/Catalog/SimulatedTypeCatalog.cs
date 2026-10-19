using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственное сведение иерархии типов; безымянная группа раскрывает S в потомков, остальные узлы — в соседей.</summary>
public sealed record SimulatedDocumentType(int Id, int? ParentId, bool IsUnnamedGroup = false);

/// <summary>Собственная проверенная искусственная иерархия типов для прежнего контракта поиска S/C и согласованных правил объединения.</summary>
/// <remarks>Uses parent traversal instead of database nested-set coordinates. Valid trees must agree with SQL L/R;
/// malformed production catalogs are not simulated. No display names or document authorization are inferred here.</remarks>
internal sealed class SimulatedTypeCatalog
{
    private readonly IReadOnlyDictionary<int, SimulatedDocumentType> types;
    private readonly IReadOnlyDictionary<int, SimulatedDocumentType[]> children;
    /// <summary>Копирует тестовый набор и отклоняет отсутствующих родителей и циклы до выполнения поиска.</summary>
    internal SimulatedTypeCatalog(IEnumerable<SimulatedDocumentType> source)
    {
        types = source.ToDictionary(x => x.Id);
        children = types.Values.Where(x => x.ParentId.HasValue).GroupBy(x => x.ParentId!.Value).ToDictionary(x => x.Key, x => x.ToArray());
        foreach (var node in types.Values)
        {
            if (node.Id <= 0) throw new ArgumentException("Invalid type identity.", nameof(source));
            var visited = new HashSet<int> { node.Id };
            int? parent = node.ParentId;
            while (parent is { } id)
            {
                if (!types.TryGetValue(id, out var ancestor) || !visited.Add(id)) throw new ArgumentException("Invalid type hierarchy.", nameof(source));
                parent = ancestor.ParentId;
            }
        }
    }
    /// <summary>Объединяет все варианты выбора; отсутствующие корни ничего не добавляют и не становятся неограниченным совпадением.</summary>
    internal HashSet<int> Resolve(DocumentTypeCriterion criterion)
    {
        var selected = new HashSet<int>();
        var descendants = new HashSet<int>();
        foreach (var choice in criterion.Selections)
        {
            if (!types.TryGetValue(choice.TypeId, out var seed)) continue;
            int? family = seed.IsUnnamedGroup ? seed.Id : seed.ParentId;
            var roots = !choice.Similar || family is null ? [seed] : children.GetValueOrDefault(family.Value) ?? [];
            foreach (var root in roots)
            {
                selected.Add(root.Id);
                if (choice.Descendants) descendants.Add(root.Id);
            }
        }
        var pending = new Queue<int>(descendants);
        while (pending.TryDequeue(out int id))
            foreach (var child in children.GetValueOrDefault(id) ?? [])
            {
                selected.Add(child.Id);
                if (descendants.Add(child.Id)) pending.Enqueue(child.Id);
            }
        return selected;
    }
}
