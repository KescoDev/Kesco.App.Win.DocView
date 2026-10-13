using DocView.Domain;

namespace DocView.Application;

/// <summary>Meaning of a database invalidation hint; receipt never authorizes a database mutation.</summary>
public enum DatabaseNotificationKind
{
    /// <summary>Requery work lists/counters after sending.</summary>
    WorkRefresh,
    /// <summary>A document received a message; requery messages and work state.</summary>
    NewMessage,
    /// <summary>Read state changed; the current database value wins over reordered packets.</summary>
    ReadState,
    /// <summary>A work placement changed; do not apply arithmetic counter deltas.</summary>
    WorkPlacement,
    /// <summary>Reload authorized folder structure.</summary>
    FolderStructure,
    /// <summary>Selected document components may be stale.</summary>
    Document,
    /// <summary>Fax folder changed; consumed by the fax adapter when B18 is migrated.</summary>
    Fax
}

/// <summary>Transport-neutral invalidation emitted by the legacy UDP decoder.</summary>
/// <remarks>
/// IDs are hints, not trusted row data. Consumers recheck access through Application services.
/// FolderId may be zero (root) or -1 (no folder in read-state messages). Action preserves the
/// legacy marker for downstream routing; Read is optional. No message body is retained.
/// </remarks>
public sealed record DatabaseNotification(DatabaseNotificationKind Kind, int EmployeeId = 0,
    int FolderId = 0, int DocumentId = 0, string Action = "", bool? Read = null)
{
    /// <summary>Local confirmed signature invalidation; UDP document hints remain whole-document by default.</summary>
    public DocumentSignatureScope? SignatureOverlay { get; init; }
}

/// <summary>A bounded set of invalidations captured for one authoritative refresh.</summary>
/// <remarks>RequiresReconciliation means hints were lost, explicitly invalidated or a previous refresh failed.
/// It must cause an authorized full refresh, never replay of missing database writes.</remarks>
public sealed record NotificationBatch(IReadOnlyList<DatabaseNotification> Notifications, bool RequiresReconciliation);
