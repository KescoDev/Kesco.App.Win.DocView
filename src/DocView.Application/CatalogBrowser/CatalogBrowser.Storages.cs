using DocView.Domain;

namespace DocView.Application;

/// <summary>Bounds and validates lazy storage-directory reads before they become chooser state.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Reads a single directory level under the browser deadline; does not capture WPF or perform writes.</summary>
    public Task<StorageDirectoryPage> StorageChildrenAsync(int? parentId, PageRequest page, CancellationToken token) =>
        Run("Catalog.StorageChildren", async ct =>
        {
            if (parentId is <= 0) throw new ArgumentOutOfRangeException(nameof(parentId));
            var result = await Storages.ReadStorageChildrenAsync(parentId, page, ct).ConfigureAwait(false);
            if (result.Items.Count > page.Size || result.Items.Select(x => x.Id).Distinct().Count() != result.Items.Count ||
                result.Items.Any(x => !ValidStorage(x) || x.ParentId != parentId)) throw new InvalidDataException("Invalid storage children.");
            return result;
        }, token);
    /// <summary>Resolves an initial selection by its actual ancestors and page offsets, never by scanning the entire directory.</summary>
    public Task<IReadOnlyList<StorageDirectoryRouteStep>> StorageRouteAsync(int id, CancellationToken token) =>
        Run("Catalog.StorageRoute", async ct =>
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
            var result = await Storages.ReadStorageRouteAsync(id, ct).ConfigureAwait(false);
            if (result.Count > 128 || result.Select(x => x.Entry.Id).Distinct().Count() != result.Count ||
                result.Any(x => !ValidStorage(x.Entry) || x.SiblingOffset < 0 || x.SiblingOffset % 100 != 0) ||
                result.Count > 0 && (result[^1].Entry.Id != id || result[0].Entry.ParentId is not null))
                throw new InvalidDataException("Invalid storage route.");
            for (int i = 1; i < result.Count; i++)
                if (result[i].Entry.ParentId != result[i - 1].Entry.Id) throw new InvalidDataException("Broken storage route.");
            return result;
        }, token);
    private IStorageLookupReader Storages => lookups as IStorageLookupReader ?? throw new NotSupportedException("Storage directory unavailable.");
    private static bool ValidStorage(StorageDirectoryEntry entry) => entry.Id > 0 && entry.ParentId is not <= 0 &&
        entry.ParentId != entry.Id && !string.IsNullOrEmpty(entry.Caption);
}
