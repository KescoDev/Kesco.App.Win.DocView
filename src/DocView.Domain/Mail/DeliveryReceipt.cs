namespace DocView.Domain;

/// <summary>External acceptance evidence; Accepted does not mean delivery to a person or physical printing.</summary>
public enum DeliveryState
{
    /// <summary>Known lack of external submission.</summary>
    NotStarted,
    /// <summary>Server/adapter returned a correlated acceptance receipt.</summary>
    Accepted,
    /// <summary>A dispatched intent may have effects; status reconciliation is required.</summary>
    Unknown
}

/// <summary>Closed diagnostics shared by mail/print/fax consumers; excludes content and dependency messages.</summary>
public enum DeliveryIssue
{
    /// <summary>No failure category.</summary>
    None,
    /// <summary>Malformed or contradictory capture.</summary>
    Invalid,
    /// <summary>Current distinct transport/operator right denied.</summary>
    Denied,
    /// <summary>Captured source version is no longer current.</summary>
    SourceChanged,
    /// <summary>Dependency or established capability is unavailable.</summary>
    Unavailable,
    /// <summary>Another owner is active, or the incoming file is still being written.</summary>
    Busy,
    /// <summary>Bounded metadata/resource reservation exhausted.</summary>
    Capacity,
    /// <summary>Cancellation before confirmed external effect.</summary>
    Cancelled,
    /// <summary>Finite operation deadline expired before confirmed effect.</summary>
    TimedOut,
    /// <summary>All-source preparation could not complete.</summary>
    PreparationFailed,
    /// <summary>Required audit/dispatch barrier is not established.</summary>
    AuditFailed,
    /// <summary>No correlated acknowledgement proves a dispatched intent's outcome.</summary>
    Unconfirmed,
    /// <summary>Receipt remains valid but an owned resource still requires explicit release.</summary>
    CleanupFailed,
    /// <summary>This identity cannot admit a fresh external action.</summary>
    AlreadyAttempted
}

/// <summary>One correlated external outcome; RemoteId is private business data, never diagnostic text.</summary>
public sealed record DeliveryReceipt(Guid IntentId, DeliveryState State, DeliveryIssue Issue, string? RemoteId = null)
{
    /// <summary>Excludes private external identifiers from incidental formatting.</summary>
    public override string ToString() => nameof(DeliveryReceipt);
    /// <summary>Validates an adapter reply before claiming acceptance; unknown remains unknown on malformed data.</summary>
    public bool IsValidFor(Guid id) => IntentId == id && Enum.IsDefined(State) && Enum.IsDefined(Issue) &&
        (RemoteId is null || RemoteId.Length is > 0 and <= 2048) &&
        (State != DeliveryState.Accepted || Issue is DeliveryIssue.None or DeliveryIssue.CleanupFailed && !string.IsNullOrWhiteSpace(RemoteId)) &&
        (State != DeliveryState.Unknown || Issue is DeliveryIssue.Unconfirmed or DeliveryIssue.CleanupFailed) &&
        (State != DeliveryState.NotStarted || RemoteId is null && Issue is not (DeliveryIssue.None or DeliveryIssue.Unconfirmed));
}
