using DocView.Domain;

namespace DocView.Application;

/// <summary>Directory contract for the source SelectArchiveDialog, independent of document access and placement mutations.</summary>
/// <remarks>Read-only, bounded and cancellable. A provider must not fabricate children or names for unavailable IDs.
/// Null parent means roots; code zero is never a selectable storage. Paths are capped at 128 levels.</remarks>
public interface IStorageLookupReader
{
    /// <summary>Reads only one direct-child page with authoritative child-existence flags.</summary>
    Task<StorageDirectoryPage> ReadStorageChildrenAsync(int? parentId, PageRequest page, CancellationToken token);
    /// <summary>Returns the full root-to-leaf route of an existing ID, empty for missing, and rejects corrupt hierarchies.</summary>
    Task<IReadOnlyList<StorageDirectoryRouteStep>> ReadStorageRouteAsync(int id, CancellationToken token);
}
