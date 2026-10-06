using DocView.Domain;

namespace DocView.Application;

/// <summary>Exact immutable request/item binding shared by the artifact and destination owners.</summary>
/// <remarks>Do not log the request: its reason and naming metadata contain document/user content.
/// The workflow creates this binding; successful leases must return this same request and plan item.</remarks>
public sealed record DiskOutputPreparationRequest(DiskOutputRequest Request, OutputPlanItem Item);

/// <summary>Successful lease transfer or safe refusal before final publication; never a partial lease.</summary>
public sealed class DiskOutputPreparation<T> where T : class
{
    private DiskOutputPreparation(T? lease, DiskOutputIssue issue) { Lease = lease; Issue = issue; }
    /// <summary>Owned lease on success; the recipient must release it even if its metadata is invalid.</summary>
    public T? Lease { get; }
    /// <summary>None only on successful transfer; excludes paths and raw dependency exceptions.</summary>
    public DiskOutputIssue Issue { get; }
    /// <summary>Transfers a completed lease; its owner may no longer clean it up behind the workflow.</summary>
    public static DiskOutputPreparation<T> Completed(T lease)
    {
        ArgumentNullException.ThrowIfNull(lease);
        return new(lease, DiskOutputIssue.None);
    }
    /// <summary>Refuses preparation without transferring resources or asserting an output effect.</summary>
    public static DiskOutputPreparation<T> Refused(DiskOutputIssue issue)
    {
        if (!Enum.IsDefined(issue) || issue is DiskOutputIssue.None or DiskOutputIssue.PublicationUnconfirmed)
            throw new ArgumentException("Invalid disk preparation refusal.");
        _ = DiskPublicationOutcome.WithoutPublication(issue == DiskOutputIssue.Cancelled ? DiskOutputStatus.Cancelled : DiskOutputStatus.Failed, issue);
        return new(null, issue);
    }
}

/// <summary>Evidence supplied by the external legacy audit/mark preparation owner, never written by this workflow.</summary>
/// <remarks>A positive existing LogDownload identity and real archive IDs must describe the leased marked
/// artifact and its exact preparation request. These values are not a statement that Application executed SQL.</remarks>
public sealed record DiskArchivePreparation(int DocumentId, int ImageId, int LogDownloadId);

/// <summary>Borrow of an already finished output artifact; not an imaging implementation or whole-file buffer.</summary>
/// <remarks>For B12/B13, the integration owner holds its existing artifact lease through publication and
/// translates ReleaseAsync into release of that hold. The source/editor resource itself must not be deleted.
/// Properties are immutable completed metadata, contain no I/O and remain readable throughout the borrow.</remarks>
public interface IDiskOutputArtifactLease
{
    /// <summary>Exact request and plan item used to produce the finished output, including reason/destination.</summary>
    DiskOutputPreparationRequest Preparation { get; }
    /// <summary>Completed nonempty byte length; publisher streams/renames through its adapter, never the UI.</summary>
    long Length { get; }
    /// <summary>Required only for archive output; local files must not carry synthetic archive admission.</summary>
    DiskArchivePreparation? ArchivePreparation { get; }
    /// <summary>Idempotently releases only owned temporary resources/holds, even after a successful publish.</summary>
    /// <remarks>Must never delete the published target; observe this independent finite cleanup token.
    /// If publication moves a temporary file, its cleanup owner must relinquish that temporary path.</remarks>
    ValueTask ReleaseAsync(CancellationToken cancellationToken);
}

/// <summary>Acquires completed artifacts from the existing preparation owner; no new renderer or DB audit port.</summary>
public interface IDiskOutputArtifactSource
{
    /// <summary>Transfers one finished lease, or returns a typed refusal without a final output effect.</summary>
    /// <remarks>The integration owner prepares archive audit/mark prerequisites beforehand. Exceptions or
    /// cancellation before successful transfer require this port to clean up its own resources. Observe the
    /// token and a finite underlying timeout; no whole-document UI buffering or fire-and-forget work.</remarks>
    ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken);
}

/// <summary>Reads current observations through the existing source owner, without defining SQL or audit writes.</summary>
public interface IDiskOutputReleaseFacts
{
    /// <summary>Returns exactly one current row for the captured item, with exact-option support and current rights.</summary>
    /// <remarks>No fallback to captured rights. The owner must retain source leases and use finite cancellable
    /// I/O; an unavailable/timed-out read must not masquerade as an empty successful authorization.</remarks>
    ValueTask<OutputFactsReadResult> ReadAsync(OutputPlanItem item, CancellationToken cancellationToken);
}

/// <summary>Workflow-owned final authorization observation passed to the destination publisher.</summary>
public interface IDiskOutputReleaseGuard
{
    /// <summary>Returns None only when the exact source and Download rights/support are still current.</summary>
    /// <remarks>Publisher calls after its last destination/collision I/O, immediately before the final effect.
    /// Any retry that repeats collision I/O requires another review. Reviews must be sequential, awaited and
    /// fully complete before PublishAsync returns. Never publish on a refusal or exception.</remarks>
    ValueTask<DiskOutputIssue> ReviewAsync(CancellationToken cancellationToken);
}

/// <summary>Prepared destination/collision reservation; still owns no completed final output.</summary>
public interface IDiskOutputDestinationLease
{
    /// <summary>Exact request/item binding used in destination validation and copy-name resolution.</summary>
    DiskOutputPreparationRequest Preparation { get; }
    /// <summary>Publishes only the completed artifact after final guard review, returning the actual effect.</summary>
    /// <remarks>CopyName must resolve races without overwriting an unrelated target. Return Published even if
    /// cancellation arrives after confirmation. Return Cancelled/Failed only with a known lack of completed
    /// publication. For remote commit acknowledgement loss return Unknown with PublicationUnconfirmed, and
    /// retain enough owner metadata for explicit reconciliation. Do not infer success from File.Exists.
    /// A non-cancellation guard refusal must be returned as Failed with that exact guard issue, never hidden
    /// as a successful/skipped empty operation. No batch, cross-volume or filesystem/SQL atomicity is promised.
    /// Observe the finite token and native
    /// deadline, await all workers. After entering this method an escaping exception cannot prove no effect.</remarks>
    ValueTask<DiskPublicationOutcome> PublishAsync(IDiskOutputArtifactLease artifact,
        IDiskOutputReleaseGuard releaseGuard, CancellationToken cancellationToken);
    /// <summary>Idempotently releases temporary reservations/handles, never the published target.</summary>
    /// <remarks>Observe the independent cleanup token; failures must be surfaced without undoing a receipt.</remarks>
    ValueTask ReleaseAsync(CancellationToken cancellationToken);
}

/// <summary>Platform publication boundary; this Application slice supplies no production filesystem adapter.</summary>
public interface IDiskOutputPublisher
{
    /// <summary>Checks destination and resolves/prepares collision intent without publishing document bytes.</summary>
    /// <remarks>Paths, Windows naming policy, bounded _copy_N probing and destination staging belong here.
    /// Success transfers one lease; on cancellation/exception before transfer the port cleans its own
    /// reservations. Preparation must not truncate/delete the final target. Every real I/O is finite/cancellable.</remarks>
    ValueTask<DiskOutputPreparation<IDiskOutputDestinationLease>> PrepareAsync(
        DiskOutputPreparationRequest preparation, CancellationToken cancellationToken);
}
