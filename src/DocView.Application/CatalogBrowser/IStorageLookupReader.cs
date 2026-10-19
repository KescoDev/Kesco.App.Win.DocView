using DocView.Domain;

namespace DocView.Application;

/// <summary>Контракт справочника исходного SelectArchiveDialog, независимый от доступа к документам и изменений размещения.</summary>
/// <remarks>Read-only, bounded and cancellable. A provider must not fabricate children or names for unavailable IDs.
/// Null parent means roots; code zero is never a selectable storage. Paths are capped at 128 levels.</remarks>
public interface IStorageLookupReader
{
    /// <summary>Читает одну страницу непосредственных потомков с достоверными признаками наличия дочерних элементов.</summary>
    Task<StorageDirectoryPage> ReadStorageChildrenAsync(int? parentId, PageRequest page, CancellationToken token);
    /// <summary>Возвращает полный путь существующего идентификатора от корня до листа либо пустой для отсутствующего; повреждённые иерархии отклоняет.</summary>
    Task<IReadOnlyList<StorageDirectoryRouteStep>> ReadStorageRouteAsync(int id, CancellationToken token);
}
