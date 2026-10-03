namespace DocView.Domain;

/// <summary>One work-list membership of a document; root is a null folder identity, never an aggregate of its children.</summary>
public sealed record WorkPlacement(int WorkItemId, WorkFolderKey Folder);

/// <summary>Authorized single-document lookup and its current employee's placements; reading does not mark messages read.</summary>
public sealed record DocumentWorkState(int DocumentId, string Title, int EmployeeId, IReadOnlyList<WorkPlacement> Placements);

/// <summary>Committed add result; Created=false means an existing membership was retained without another insert.</summary>
/// <remarks>Retain WorkItemId for future work-history reconciliation; never infer that an existing row belongs to this operation.</remarks>
public sealed record WorkPlacementReceipt(int DocumentId, WorkPlacement Placement, bool Created);
