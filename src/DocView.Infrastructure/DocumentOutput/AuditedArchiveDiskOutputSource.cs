using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Original five-target audit before actual marked preparation and finished-handle transfer for one exact archive batch.</summary>
/// <remarks>Borrowed ports/original leases, owned partial/finished outputs. No path reopen or second artifact store.
/// Retain this owner and its audit observations after uncertainty; do not construct a replacement to retry Unknown.
/// Recipient workflow does final fresh review and owns each transferred borrow. Close follows workflow drain and
/// independently retries owned output cleanup; neither audit nor published files are rolled back or deleted.</remarks>
public sealed class AuditedArchiveDiskOutputSource : IDiskOutputArtifactSource, IAsyncDisposable
{
    private readonly ProcessEditingArtifactProvider provider;
    private readonly DiskOutputRequest request;
    private readonly IDiskOutputReleaseFacts facts;
    private readonly DocumentReleaseAdmission admission;
    private readonly ImmutableDictionary<Guid, IEditingArtifactLease> sources;
    private readonly int employeeId;
    private readonly string machineName, destinationDirectory;
    private readonly ILogger logger;
    private readonly Func<OutputPlanItem, ImmutableDictionary<Guid, NativeExternalPageOverlays>>? externalOverlays;
    private readonly SemaphoreSlim operation = new(1, 1);
    private readonly CancellationTokenSource lifetime = new();
    private readonly object resources = new();
    private readonly HashSet<Guid> attempted = [];
    private readonly Dictionary<Guid, DocumentReleaseAuditResult> observations = [];
    private readonly Dictionary<Guid, OwnedOutput> outputs = [];
    private bool closing;
    private sealed class OwnedOutput(IEditingArtifactLease lease)
    {
        internal IEditingArtifactLease Lease { get; } = lease;
        internal FinishedDiskOutputArtifact? Transfer { get; set; }
    }

    /// <summary>Binds actual source leases, principal metadata and a trusted directory matching this destination registration.</summary>
    public AuditedArchiveDiskOutputSource(ProcessEditingArtifactProvider provider, DiskOutputRequest request,
        IDiskOutputReleaseFacts facts, DocumentReleaseAdmission admission, IReadOnlyDictionary<Guid, IEditingArtifactLease> sources,
        int employeeId, string machineName, string destinationDirectory, ILogger? logger = null,
        Func<OutputPlanItem, ImmutableDictionary<Guid, NativeExternalPageOverlays>>? externalOverlays = null)
    {
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider)); this.request = request ?? throw new ArgumentNullException(nameof(request));
        this.facts = facts ?? throw new ArgumentNullException(nameof(facts)); this.admission = admission ?? throw new ArgumentNullException(nameof(admission));
        this.logger = logger ?? NullLogger.Instance;
        this.externalOverlays = externalOverlays;
        ArgumentNullException.ThrowIfNull(sources);
        if (employeeId <= 0 || string.IsNullOrWhiteSpace(machineName) || machineName.Length > DocumentReleaseAuditRequest.MaximumMachineLength ||
            string.IsNullOrWhiteSpace(destinationDirectory) || destinationDirectory.Length > DocumentReleaseAuditRequest.MaximumDirectoryLength ||
            request.Plan.Items.Length > 16 || sources.Count != request.Plan.Items.Length || request.Plan.Items.Any(item =>
                item.ReviewedFacts.Source is not ArchiveOutputSource || item.ContentKind != OutputContentKind.Paged ||
                !sources.TryGetValue(item.ReviewedFacts.ItemId, out var lease) || lease is null || item.Artifacts.Length != 1 ||
                item.Artifacts[0].ArtifactId != lease.Id || item.Pages.Any(page => page.ArtifactId != lease.Id)))
            throw new ArgumentException("Exact bounded admitted archive composition required.");
        this.sources = sources.ToImmutableDictionary(); this.employeeId = employeeId; this.machineName = machineName; this.destinationDirectory = destinationDirectory;
    }

    /// <summary>Original typed audit outcomes, retained independently of file/publication success; never infer an ID for Unknown.</summary>
    public ImmutableDictionary<Guid, DocumentReleaseAuditResult> AuditObservations
    { get { lock (resources) return observations.ToImmutableDictionary(); } }

    /// <inheritdoc />
    public async ValueTask<DiskOutputPreparation<IDiskOutputArtifactLease>> AcquireAsync(DiskOutputPreparationRequest preparation, CancellationToken cancellationToken)
    {
        if (!await operation.WaitAsync(0, cancellationToken).ConfigureAwait(false)) return Refuse(DiskOutputIssue.Busy);
        OwnedOutput? owned = null; bool transferred = false;
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, lifetime.Token); deadline.CancelAfter(TimeSpan.FromMinutes(5));
        try
        {
            if (closing) return Refuse(DiskOutputIssue.OwnerClosed);
            if (preparation is null || !ReferenceEquals(preparation.Request, request) ||
                !request.Plan.Items.Any(item => ReferenceEquals(item, preparation.Item))) return Refuse(DiskOutputIssue.ProtocolViolation);
            var item = preparation.Item;
            if (!attempted.Add(item.ReviewedFacts.ItemId)) return Refuse(DiskOutputIssue.AuditAdmissionMissing);
            var issue = await ReviewAsync(item, deadline.Token).ConfigureAwait(false); if (issue != DiskOutputIssue.None) return Refuse(issue);
            var archive = (ArchiveOutputSource)item.ReviewedFacts.Source;
            try { NativeOutputDiagnosticEvents.Stage(logger, request.OperationId, NativeOutputDiagnosticStep.ReleaseAudit); } catch { }
            var audit = await admission.AdmitArchiveAsync(archive.DocumentId, archive.ImageId, machineName, destinationDirectory,
                request.Plan.RawReason, deadline.Token).ConfigureAwait(false);
            lock (resources) observations.Add(item.ReviewedFacts.ItemId, audit);
            try
            {
                NativeOutputDiagnosticEvents.Audit(logger, request.OperationId, item.ReviewedFacts.ItemId, audit.Status,
                audit.Issue, audit.AdmissionId ?? 0);
            }
            catch { }
            if (audit.Status != DocumentReleaseAuditStatus.Admitted) return Refuse(DiskOutputIssue.AuditAdmissionMissing);
            issue = await ReviewAsync(item, deadline.Token).ConfigureAwait(false); if (issue != DiskOutputIssue.None) return Refuse(issue);
            var graph = new DocumentEditingSnapshot(item.ReviewedFacts.EditingRevision, item.Pages, item.Format!.Value, false, false, false, false, item.Annotations);
            try { NativeOutputDiagnosticEvents.Stage(logger, request.OperationId, NativeOutputDiagnosticStep.MarkedOutput); } catch { }
            var mark = new NativeArchiveReleaseMark(audit.AdmissionId!.Value, archive.ImageId, employeeId);
            var output = externalOverlays is null
                ? await provider.PrepareMarkedNativeOutputAsync(graph, [sources[item.ReviewedFacts.ItemId]], mark, deadline.Token).ConfigureAwait(false)
                : await provider.PrepareMarkedNativeOutputAsync(graph, [sources[item.ReviewedFacts.ItemId]], mark, externalOverlays(item), deadline.Token).ConfigureAwait(false);
            owned = new(output); lock (resources) outputs.Add(output.Id, owned);
            var descriptor = new DocumentSaveArtifact(output.Id, output.PreferredOutput, output.NativePages.Length, output.Bytes, output.Sha256);
            await using var borrow = await provider.BorrowFinishedSaveArtifactAsync(descriptor, deadline.Token).ConfigureAwait(false);
            var captured = owned;
            owned.Transfer = borrow.Transfer((stream, length, release) => FinishedDiskOutputArtifact.BorrowArchive(preparation, stream, length,
                new(archive.DocumentId, archive.ImageId, audit.AdmissionId.Value), async ct =>
                {
                    await release(ct).ConfigureAwait(false);
                    await captured.Lease.DisposeAsync().ConfigureAwait(false);
                    lock (resources) outputs.Remove(captured.Lease.Id);
                }));
            transferred = true; return DiskOutputPreparation<IDiskOutputArtifactLease>.Completed(owned.Transfer);
        }
        finally
        {
            try
            {
                if (owned is not null && !transferred)
                {
                    await owned.Lease.DisposeAsync().ConfigureAwait(false);
                    lock (resources) outputs.Remove(owned.Lease.Id);
                }
            }
            finally { operation.Release(); }
        }
    }

    private async ValueTask<DiskOutputIssue> ReviewAsync(OutputPlanItem item, CancellationToken token)
    {
        var current = await facts.ReadAsync(item, token).ConfigureAwait(false);
        return current.Status == OutputFactsReadStatus.Completed && current.Facts.Length == 1 ? DiskOutputReleaseReview.Check(item, current.Facts[0]) :
            current.Status == OutputFactsReadStatus.TimedOut ? DiskOutputIssue.TimedOut : DiskOutputIssue.FactsUnavailable;
    }
    private static DiskOutputPreparation<IDiskOutputArtifactLease> Refuse(DiskOutputIssue issue) => DiskOutputPreparation<IDiskOutputArtifactLease>.Refused(issue);

    /// <summary>Cancels/joins acquisition and retries every retained partial/finished output; failure leaves this owner available for repeated close.</summary>
    public async ValueTask DisposeAsync()
    {
        closing = true; lifetime.Cancel();
        if (!await operation.WaitAsync(TimeSpan.FromMinutes(6)).ConfigureAwait(false)) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
        try
        {
            OwnedOutput[] retained; lock (resources) retained = outputs.Values.ToArray(); bool failed = false;
            foreach (var output in retained)
            {
                try
                {
                    using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    if (output.Transfer is not null) await output.Transfer.ReleaseAsync(limit.Token).ConfigureAwait(false);
                    else { await output.Lease.DisposeAsync().ConfigureAwait(false); lock (resources) outputs.Remove(output.Lease.Id); }
                }
                catch (Exception) { failed = true; }
            }
            if (failed) throw new DiskOutputFilesystemException(DiskOutputIssue.CleanupRequired);
        }
        finally { operation.Release(); }
    }
}
