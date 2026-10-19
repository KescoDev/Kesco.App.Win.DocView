using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Искусственная запись каталога хранения с включительными координатами дерева, соответствующими допустимому прежнему вложенному множеству.</summary>
public sealed record SimulatedStorage(int Id, int Left, int Right);

/// <summary>Собственный искусственный каталог поиска хранилищ; доступ к БД и исправление каталога не имитируются.</summary>
internal sealed class SimulatedStorageCatalog
{
    private readonly IReadOnlyDictionary<int,SimulatedStorage> nodes;
    /// <summary>Копирует неизменные сведения и отклоняет неверные идентификаторы, интервалы и дубликаты идентификаторов.</summary>
    internal SimulatedStorageCatalog(IEnumerable<SimulatedStorage> source)
    {
        nodes = source.ToDictionary(x => x.Id);
        if (nodes.Values.Any(x => x.Id <= 0 || x.Left <= 0 || x.Right <= x.Left))
            throw new ArgumentException("Invalid synthetic storage interval.", nameof(source));
    }
    /// <summary>Определяет ненулевой положительный выбор один раз на запрос; отсутствующие корни потомков не дают идентификаторов.</summary>
    internal HashSet<int> Resolve(ImageStorageCriterion criterion)
    {
        if (!criterion.Descendants) return [criterion.StorageId];
        return nodes.TryGetValue(criterion.StorageId, out var root)
            ? nodes.Values.Where(x => root.Left <= x.Left && x.Right <= root.Right).Select(x => x.Id).ToHashSet()
            : [];
    }
}
