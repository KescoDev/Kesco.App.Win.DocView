using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явная иерархия хранилищ; Order соответствует исходному L и независим от идентификатора и названия.</summary>
public sealed record SimulatedStorageDirectoryEntry(int Id, int? ParentId, string Caption, int Order);
/// <summary>Справочник хранилищ только стенда с ограниченными страницами и проверяемым обходом пути, без имитации прав SQL.</summary>
public sealed partial class SimulatedCatalogStore : IStorageLookupReader
{
    private IReadOnlyList<SimulatedStorageDirectoryEntry> storageDirectory = [];
    /// <summary>Иерархия сборки зависимостей с защитным копированием; отсутствующие данные не превращаются в выдуманные записи.</summary>
    public IReadOnlyList<SimulatedStorageDirectoryEntry> StorageDirectory
    { get => storageDirectory; init => storageDirectory = Array.AsReadOnly(value.ToArray()); }
    /// <inheritdoc />
    public Task<StorageDirectoryPage> ReadStorageChildrenAsync(int? parentId, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = StorageSiblings(parentId).Skip(page.Offset).Take(page.Size + 1).Select(StorageObservation).ToArray();
        return Task.FromResult(new StorageDirectoryPage(rows.Take(page.Size).ToArray(), rows.Length > page.Size));
    }
    /// <inheritdoc />
    public Task<IReadOnlyList<StorageDirectoryRouteStep>> ReadStorageRouteAsync(int id, CancellationToken token)
    {
        var result = new List<StorageDirectoryRouteStep>(); var visited = new HashSet<int>();
        int? current = id;
        while (current is { } next)
        {
            token.ThrowIfCancellationRequested();
            if (!visited.Add(next) || result.Count >= 128) throw new InvalidDataException("Cyclic or excessive storage hierarchy.");
            var entry = storageDirectory.SingleOrDefault(x => x.Id == next && x.Id > 0);
            if (entry is null)
            { if (result.Count == 0) return Task.FromResult<IReadOnlyList<StorageDirectoryRouteStep>>([]); throw new InvalidDataException("Missing storage parent."); }
            int index = Array.FindIndex(StorageSiblings(entry.ParentId).ToArray(), x => x.Id == next);
            result.Add(new(StorageObservation(entry), index / 100 * 100)); current = entry.ParentId;
        }
        result.Reverse(); return Task.FromResult<IReadOnlyList<StorageDirectoryRouteStep>>(result.AsReadOnly());
    }
    private IEnumerable<SimulatedStorageDirectoryEntry> StorageSiblings(int? parentId) => storageDirectory.Where(x => x.Id > 0 && x.ParentId == parentId).OrderBy(x => x.Order).ThenBy(x => x.Id);
    private StorageDirectoryEntry StorageObservation(SimulatedStorageDirectoryEntry x) => new(x.Id, x.ParentId, x.Caption, storageDirectory.Any(c => c.Id > 0 && c.ParentId == x.Id));
}
