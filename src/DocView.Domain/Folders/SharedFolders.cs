namespace DocView.Domain;

/// <summary>Effective permission inherited from an explicit shared-folder ancestor, never a document-content permission.</summary>
public enum SharedFolderAccess : byte
{
    /// <summary>Allows authorized document browsing only.</summary>
    ReadOnly = 0,
    /// <summary>Also allows changing memberships of this shared folder, without controlling the owner's other work.</summary>
    FullAccess = 1
}

/// <summary>Actual owner and non-root folder identity captured by shared navigation; does not impersonate that owner.</summary>
public sealed record SharedFolderKey
{
    /// <summary>Owner recorded by the existing folder/work records.</summary>
    public int OwnerId { get; }
    /// <summary>Non-root database folder identity.</summary>
    public int FolderId { get; }
    /// <summary>Rejects roots and invalid identities before calling an adapter.</summary>
    public SharedFolderKey(int ownerId, int folderId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ownerId); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId); OwnerId = ownerId; FolderId = folderId; }
    /// <summary>Logical membership identity used in committed receipts, not an authorization grant.</summary>
    public WorkFolderKey Membership => new(OwnerId, FolderId);
}

/// <summary>One deduplicated visible shared folder; ParentId is null when its real parent is not shared.</summary>
public sealed record SharedFolder(SharedFolderKey Key, int? ParentId, string Name, string OwnerName, int SortOrder, SharedFolderAccess Access);

/// <summary>Explicit shared origin for viewer/messages/lookups; adapters recheck current grant, membership and document rights.</summary>
public sealed record SharedDocumentContext(SharedFolderKey Folder) : DocumentReadContext;

/// <summary>Direct grant with complete server audit revision, used only by actual-owner grant management.</summary>
public sealed record SharedFolderGrant(int Id, WorkFolderKey Folder, int RecipientId, string RecipientName,
    SharedFolderAccess Access, int ModifiedBy, DateTime ModifiedUtc);

/// <summary>One immediate grant intent; a null access removes a captured original, a null original creates a grant.</summary>
public sealed record SharedGrantEdit(int RecipientId, SharedFolderAccess? Access, SharedFolderGrant? Original);

/// <summary>Confirmed complete grant-series outcome; failures after dispatch carry separate partial evidence.</summary>
public enum SharedGrantOutcome
{
    /// <summary>Requested changes committed.</summary>
    Completed,
    /// <summary>All requested values already matched.</summary>
    Unchanged,
    /// <summary>Initial captured originals no longer matched; no writes occurred.</summary>
    Stale,
    /// <summary>A new recipient already has a direct grant; refresh before editing.</summary>
    Duplicate,
    /// <summary>Owner/folder/recipient is not currently available.</summary>
    Unavailable
}

/// <summary>Post-trigger direct grant snapshot for confirmed owner management; deleted rows are absent.</summary>
public sealed record SharedGrantReceipt(SharedGrantOutcome Outcome, IReadOnlyList<SharedFolderGrant> Grants);
