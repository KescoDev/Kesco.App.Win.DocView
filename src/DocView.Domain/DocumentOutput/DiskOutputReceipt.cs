using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Per-item external-effect classification; batch completion alone never proves file publication.</summary>
public enum DiskOutputStatus
{
    /// <summary>A completed file was confirmed by the publisher.</summary>
    Published,
    /// <summary>No attempt was made, for example because the owner was busy or a preceding commit is unknown.</summary>
    Skipped,
    /// <summary>Cancellation before the final effect; a confirmed file must never be classified this way.</summary>
    Cancelled,
    /// <summary>Known refusal/failure without a completed publication.</summary>
    Failed,
    /// <summary>Commit was entered but its effect could not be established; explicit reconciliation is required.</summary>
    Unknown
}

/// <summary>Closed safe diagnostics; paths, provider exception messages and document names are not diagnostics.</summary>
public enum DiskOutputIssue
{
    /// <summary>No diagnostic.</summary>
    None,
    /// <summary>This workflow already owns a batch; no queue or duplicate concurrent release is created.</summary>
    Busy,
    /// <summary>An earlier lease could not be released; explicit cleanup recovery is required.</summary>
    CleanupRequired,
    /// <summary>The owner was closed; it cannot start another publication.</summary>
    OwnerClosed,
    /// <summary>The adapter's explicit registrations/leases/bytes/jobs/probe reservation limit was exceeded.</summary>
    CapacityExceeded,
    /// <summary>The exact logical name is unsupported by the destination platform; it was not silently repaired.</summary>
    UnsupportedName,
    /// <summary>An earlier uncertain commit or broken publisher contract stopped later items.</summary>
    NotAttempted,
    /// <summary>Artifact was incomplete or bound to a different immutable request/item.</summary>
    InvalidPreparation,
    /// <summary>Archive admission/mark preparation from the existing audit owner was not established.</summary>
    AuditAdmissionMissing,
    /// <summary>The current source or editing revision no longer matches the capture.</summary>
    SourceChanged,
    /// <summary>Current exact observations could not be obtained.</summary>
    FactsUnavailable,
    /// <summary>Current Download authorization is denied.</summary>
    RightsDenied,
    /// <summary>The exact requested output cannot be handled by the adapter.</summary>
    UnsupportedCapability,
    /// <summary>The destination registration is unavailable or invalid.</summary>
    DestinationUnavailable,
    /// <summary>The adapter's bounded collision search did not establish an available target.</summary>
    CollisionExhausted,
    /// <summary>The adapter established a locked-target failure.</summary>
    Locked,
    /// <summary>The adapter established a filesystem authorization failure.</summary>
    AccessDenied,
    /// <summary>The adapter established insufficient destination space.</summary>
    DiskFull,
    /// <summary>The finite operation deadline expired before a confirmed publication.</summary>
    TimedOut,
    /// <summary>The caller cancelled before a final effect.</summary>
    Cancelled,
    /// <summary>A dependency failed without disclosing its raw exception.</summary>
    DependencyFailure,
    /// <summary>A port violated its receipt, identity or final-review contract.</summary>
    ProtocolViolation,
    /// <summary>The final filesystem effect has no reliable acknowledgement.</summary>
    PublicationUnconfirmed,
    /// <summary>The caller explicitly chose to keep an occupied destination file.</summary>
    ExistingFileSkipped
}

/// <summary>Resource-release outcome, independent of whether a completed file was published.</summary>
public enum DiskOutputCleanupStatus
{
    /// <summary>No lease was acquired.</summary>
    NotRequired,
    /// <summary>Every acquired lease was released.</summary>
    Released,
    /// <summary>At least one lease failed to release; its owner must reconcile temporary resources.</summary>
    Failed,
    /// <summary>Release exceeded its independent finite deadline.</summary>
    TimedOut
}

/// <summary>Publisher confirmation of one finished file; contains no platform path or claim of SQL audit.</summary>
/// <remarks>LogicalFileName is content, not telemetry. PublicationId must identify the actual completed effect
/// for later platform reconciliation, not merely the authorization/preparation decision.</remarks>
public sealed record DiskPublishedFile(Guid OperationId, Guid ItemId, DiskOutputDestination Destination,
    Guid PublicationId, string LogicalFileName, long Length);

/// <summary>Mutually exclusive file receipt or typed nonpublication outcome supplied by a publisher.</summary>
public sealed class DiskPublicationOutcome
{
    private DiskPublicationOutcome(DiskOutputStatus status, DiskOutputIssue issue, DiskPublishedFile? file)
    { Status = status; Issue = issue; File = file; }

    /// <summary>Actual effect classification, not inferred from target existence.</summary>
    public DiskOutputStatus Status { get; }
    /// <summary>Safe diagnostic; successful confirmation has None.</summary>
    public DiskOutputIssue Issue { get; }
    /// <summary>Present only for Published; workflow additionally checks request identity, name and length.</summary>
    public DiskPublishedFile? File { get; }

    /// <summary>Captures a publisher confirmation; malformed metadata must still be rejected by the workflow.</summary>
    public static DiskPublicationOutcome Published(DiskPublishedFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new(DiskOutputStatus.Published, DiskOutputIssue.None, file);
    }

    /// <summary>Creates a typed outcome without a fabricated file receipt.</summary>
    public static DiskPublicationOutcome WithoutPublication(DiskOutputStatus status, DiskOutputIssue issue)
    {
        if (!Enum.IsDefined(status) || status == DiskOutputStatus.Published || !Enum.IsDefined(issue) ||
            issue == DiskOutputIssue.None || !ValidCombination(status, issue))
            throw new ArgumentException("Invalid disk output outcome.");
        return new(status, issue, null);
    }

    private static bool ValidCombination(DiskOutputStatus status, DiskOutputIssue issue) => status switch
    {
        DiskOutputStatus.Cancelled => issue == DiskOutputIssue.Cancelled,
        DiskOutputStatus.Skipped => issue is DiskOutputIssue.Busy or DiskOutputIssue.NotAttempted or
            DiskOutputIssue.CleanupRequired or DiskOutputIssue.OwnerClosed or DiskOutputIssue.ExistingFileSkipped,
        DiskOutputStatus.Unknown => issue is DiskOutputIssue.PublicationUnconfirmed or DiskOutputIssue.ProtocolViolation,
        DiskOutputStatus.Failed => issue is not (DiskOutputIssue.Cancelled or DiskOutputIssue.PublicationUnconfirmed or
            DiskOutputIssue.Busy or DiskOutputIssue.NotAttempted or DiskOutputIssue.CleanupRequired or DiskOutputIssue.OwnerClosed or DiskOutputIssue.ExistingFileSkipped),
        _ => false
    };
}

/// <summary>Observable bounded owner lifecycle; a failed close never silently discards unresolved leases.</summary>
public enum DiskOutputOwnerState
{
    /// <summary>No owned operation/resources; a submission may begin.</summary>
    Ready,
    /// <summary>One batch owns preparation/publication/cleanup.</summary>
    Running,
    /// <summary>At most one item's unresolved leases block further submissions.</summary>
    Quarantined,
    /// <summary>One explicit recovery owns idempotent cleanup; publication is forbidden.</summary>
    Recovering,
    /// <summary>Close has cancelled the active job and is awaiting its owned completion.</summary>
    Closing,
    /// <summary>Closed admission with unresolved resources; recovery remains available.</summary>
    ClosedQuarantined,
    /// <summary>Closed admission, all owned resources have been released.</summary>
    Closed
}

/// <summary>Explicit cleanup/close result without replaying a file or modifying an earlier publication receipt.</summary>
public sealed record DiskOutputRecoveryResult(DiskOutputOwnerState State, DiskOutputCleanupStatus Cleanup, DiskOutputIssue Issue);

/// <summary>Exact item outcome plus independent resource/port diagnostics; never rolls back a published receipt.</summary>
public sealed record DiskOutputItemResult(Guid ItemId, DiskPublicationOutcome Publication,
    DiskOutputCleanupStatus Cleanup, DiskOutputIssue WorkflowIssue = DiskOutputIssue.None);

/// <summary>Ordered per-item results, including unattempted items; no successful empty/partial batch flag.</summary>
public sealed record DiskOutputBatchResult(Guid OperationId, ImmutableArray<DiskOutputItemResult> Items)
{
    /// <summary>Only confirmed publications; unknown commits and failed cleanup cannot fabricate files.</summary>
    public IEnumerable<DiskPublishedFile> PublishedFiles => Items
        .Where(item => item.Publication.Status == DiskOutputStatus.Published)
        .Select(item => item.Publication.File!);
}
