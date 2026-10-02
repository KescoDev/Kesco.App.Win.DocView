namespace DocView.Domain;

/// <summary>Read-only storage-directory observation. HasChildren describes the directory, independent of loaded visuals.</summary>
public sealed record StorageDirectoryEntry(int Id, int? ParentId, string Caption, bool HasChildren);
/// <summary>Bounded direct children in provider order; look-ahead does not imply that descendants were loaded.</summary>
public sealed record StorageDirectoryPage(IReadOnlyList<StorageDirectoryEntry> Items, bool HasMore);
/// <summary>One root-to-leaf route step and the 100-row sibling page needed to reveal it lazily.</summary>
public sealed record StorageDirectoryRouteStep(StorageDirectoryEntry Entry, int SiblingOffset);
