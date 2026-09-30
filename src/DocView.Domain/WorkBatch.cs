namespace DocView.Domain;

/// <summary>Explicit user intent for one folder across the captured documents; absent changes preserve mixed memberships.</summary>
public sealed record WorkFolderChange(WorkFolderKey Folder, bool Present);

/// <summary>Authorized documents and unread-message identities used by the placement/end-work confirmation workflow.</summary>
public sealed record WorkBatchSnapshot(IReadOnlyList<DocumentWorkState> Documents, IReadOnlyList<int> UnreadDocumentIds);

/// <summary>One atomic membership edit or end-work request. EndWork removes every placement for the captured authorized employee; ReadMessages is explicit consent.</summary>
public sealed record WorkBatchRequest(int EmployeeId, IReadOnlyList<int> DocumentIds,
    IReadOnlyList<WorkFolderChange> Changes, bool EndWork = false, bool ReadMessages = false);

/// <summary>Confirmed transaction counts; archive documents/files are never deleted by this workflow.</summary>
public sealed record WorkBatchReceipt(int Added, int Removed, int ReadDocuments);
