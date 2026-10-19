namespace DocView.Domain;

/// <summary>Explicit user intent for one folder across the captured documents; absent changes preserve mixed memberships.</summary>
public sealed record WorkFolderChange(WorkFolderKey Folder, bool Present);

/// <summary>Authorized documents and unread-message identities used by the placement/end-work confirmation workflow.</summary>
public sealed record WorkBatchSnapshot(IReadOnlyList<DocumentWorkState> Documents, IReadOnlyList<int> UnreadDocumentIds);

/// <summary>One atomic membership edit or end-work request. EndWork removes every placement for the captured authorized employee; ReadMessages is explicit consent.</summary>
public sealed record WorkBatchRequest(int EmployeeId, IReadOnlyList<int> DocumentIds,
    IReadOnlyList<WorkFolderChange> Changes, bool EndWork = false, bool ReadMessages = false);

/// <summary>Confirmed membership counts; archive documents/files are never deleted by this workflow.</summary>
public sealed record WorkBatchReceipt(int Added, int Removed, int ReadDocuments)
{
    /// <summary>Observed successful membership transitions after triggers; provider-specific transaction boundaries are not inferred here.</summary>
    public IReadOnlyList<WorkMembershipChange> Changes { get; init; } = [];
}

/// <summary>One changed document/employee/folder membership. Present is the committed state; the previous state is its opposite.</summary>
/// <remarks>History restores logical placements, not row identities or incidental message read timestamps.</remarks>
public sealed record WorkMembershipChange(int DocumentId, WorkFolderKey Folder, bool Present);
