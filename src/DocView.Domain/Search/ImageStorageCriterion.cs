namespace DocView.Domain;

/// <summary>Searches authorized image placements in a storage location, optionally including descendants.</summary>
/// <remarks>Zero means any assigned storage. Exclusion requires an image to exist and no image
/// in the specified storage; it is not satisfied by merely finding a different image elsewhere.
/// Legacy exclusion has no descendant expansion. DIV-022 makes a missing descendant root match nothing.</remarks>
public sealed class ImageStorageCriterion : DocumentCriterion
{
    /// <summary>Storage identity, or zero for the legacy any-storage selection.</summary>
    public int StorageId { get; }
    /// <summary>Expand a positive selection to its inclusive subtree at execution.</summary>
    public bool Descendants { get; }
    /// <summary>Exclude documents having any image in the specified storage.</summary>
    public bool Excluded { get; }
    /// <summary>Captures placement semantics without consulting the catalog or accessing image files.</summary>
    public ImageStorageCriterion(int storageId, bool descendants = false, bool excluded = false)
    {
        if (storageId < 0) throw new ArgumentOutOfRangeException(nameof(storageId));
        if (excluded && descendants) throw new ArgumentException("Legacy storage exclusion does not expand descendants.", nameof(descendants));
        StorageId = storageId; Descendants = descendants; Excluded = excluded;
    }
}
