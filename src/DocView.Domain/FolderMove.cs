namespace DocView.Domain;

/// <summary>Legacy folder-drop intent: ordinary drop enters a parent, Ctrl-drop inserts before another folder.</summary>
public enum FolderMoveKind
{
    /// <summary>Becomes the destination's last child; an unchanged non-root parent preserves order, but root drops append.</summary>
    Into,
    /// <summary>Becomes the preceding sibling of the destination, possibly under a different parent.</summary>
    Before
}

/// <summary>Immutable own-folder move intent used by the controller, use case and persistence providers.</summary>
/// <remarks>Identity rules are independent of storage. Providers additionally recheck rights, existence and ancestry under a transaction.</remarks>
public sealed record FolderMove(WorkFolderKey Source, WorkFolderKey Destination, FolderMoveKind Kind)
{
    /// <summary>Rejects roots, self-targets, cross-owner moves and placing a folder before an employee root.</summary>
    public bool HasValidIdentities => Source.FolderId.HasValue && Source != Destination &&
        Source.EmployeeId == Destination.EmployeeId && Enum.IsDefined(Kind) &&
        (Kind != FolderMoveKind.Before || Destination.FolderId.HasValue);
}
