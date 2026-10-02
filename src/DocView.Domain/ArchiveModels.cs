namespace DocView.Domain;

/// <summary>A folder in an employee's work area; a null folder ID denotes the unfiled «В работе» root.</summary>
/// <remarks>Employee IDs are database identities, never supplied usernames or authorization grants.</remarks>
public sealed record WorkFolderKey
{
    /// <summary>Owner whose authorized work area contains this folder.</summary>
    public int EmployeeId { get; }
    /// <summary>Folder identity, or null for documents not assigned to a folder.</summary>
    public int? FolderId { get; }

    /// <summary>Rejects invalid identities before any adapter is called. Null, not zero, represents the root.</summary>
    public WorkFolderKey(int employeeId, int? folderId = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(employeeId);
        if (folderId.HasValue) ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId.Value);
        EmployeeId = employeeId;
        FolderId = folderId;
    }
}

/// <summary>An own/common/substituted employee workspace authorized for work operations by the current principal. CanManageFolders is an own-identity UI capability, never a write authorization grant.</summary>
public sealed record ArchiveEmployee(int Id, string Name, bool CanManageFolders = false);

/// <summary>A visible work folder, ordered by the legacy nested-set L field; ownership is part of its identity.</summary>
public sealed record WorkFolder(WorkFolderKey Key, int? ParentId, string Name, int SortOrder);

/// <summary>Immutable navigation snapshot returned by the archive provider; an empty employee list means no registered workspace.</summary>
public sealed record ArchiveWorkspace(IReadOnlyList<ArchiveEmployee> Employees, IReadOnlyList<WorkFolder> Folders)
{
    /// <summary>Optional direct-folder counts supplied together with navigation, never inferred from a single visible page.</summary>
    public IReadOnlyList<FolderCounter> Counters { get; init; } = [];
}

/// <summary>A visible work-list row. Read state and accounting marks are observations, never inferred permissions.</summary>
/// <remarks>Title fallback, message time and newline formatting are supplied using the legacy query's semantics.</remarks>
public sealed record WorkDocument(int WorkItemId, int DocumentId, string TypeName, string Title,
    string Number, DateTime? DocumentDate, string Description, DateTime? MessageAt,
    bool IsRead, int? MainImageId, string AccountingMarks);

/// <summary>A metadata card for a document still visible in the requested work folder; does not open or mark its image read.</summary>
public sealed record DocumentDetails(int DocumentId, string Title, string TypeName, string Number,
    DateTime? DocumentDate, string Description, byte Protection, int? MainImageId, DateTime SavedAt, DateTime ModifiedAt);

/// <summary>Bounded list request so one folder cannot allocate its entire archive in the UI.</summary>
public sealed record PageRequest
{
    /// <summary>Rows preceding this page in the provider's stable ordering.</summary>
    public int Offset { get; }
    /// <summary>Maximum visible rows, excluding the look-ahead row.</summary>
    public int Size { get; }

    /// <summary>Full-list document ordering. Directory/tree callers leave this at Default.</summary>
    public DocumentSort Sort { get; }

    /// <summary>Creates a page of at most 200 rows; offset arithmetic reserves one look-ahead row.</summary>
    public PageRequest(int offset = 0, int size = 100, DocumentSort? sort = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        if (size is < 1 or > 200 || offset > int.MaxValue - size - 1) throw new ArgumentOutOfRangeException(nameof(size));
        Offset = offset;
        Size = size;
        Sort = sort ?? DocumentSort.Default;
    }
}

/// <summary>One ordered page; HasMore is determined by one extra row, without an expensive whole-folder count.</summary>
public sealed record DocumentPage(IReadOnlyList<WorkDocument> Items, bool HasMore);
