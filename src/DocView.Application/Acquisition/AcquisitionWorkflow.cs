using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Owned read hold on a ready exact file version; original deletion is outside this interface.</summary>
public interface IIncomingFileRead : IAsyncDisposable
{
    /// <summary>Captured ready metadata, unchanged through the read hold.</summary>
    IncomingFile File { get; }
    /// <summary>Read-only owned stream. Save consumer must register/borrow it without reopening a UI path.</summary>
    Stream Content { get; }
}
/// <summary>Scoped lazy source, version probes and bounded notifications; platform adapter owns handles/watchers.</summary>
public interface IIncomingFileSource : IAsyncDisposable
{
    /// <summary>Reads one scoped basename/version for a fax locator without enumerating the whole folder; unsupported sources refuse.</summary>
    ValueTask<IncomingFile?> FindAsync(string relativeName, CancellationToken token) =>
        ValueTask.FromException<IncomingFile?>(new DeliveryRefusalException(DeliveryIssue.Unavailable));
    /// <summary>Reads at most 100 entries; inaccessible/capacity conditions are explicit typed failures.</summary>
    ValueTask<IncomingFilePage> ListAsync(string? continuation, CancellationToken token);
    /// <summary>Returns a ready exact-version read hold or typed busy/changed/unavailable refusal.</summary>
    ValueTask<IIncomingFileRead> OpenReadyAsync(IncomingFile file, CancellationToken token);
    /// <summary>Invalidations only; overflow requires bounded rescan and never silently loses correctness.</summary>
    IAsyncEnumerable<IncomingFileChange> ChangesAsync(CancellationToken token);
}
/// <summary>Separate new-acquisition versus captured add-to-current intent.</summary>
public enum AcquisitionMode
{
    /// <summary>Creates a new archive document after actual B13 admission.</summary>
    NewDocument,
    /// <summary>Adds to a captured unsigned current-document target.</summary>
    AddToCurrent
}
/// <summary>Immutable target authority supplied by the actual B13/editor owner, not the active UI selection.</summary>
public sealed record AcquisitionTarget(int DocumentId, int? ImageId, Guid ContextId, bool Signed)
{
    /// <summary>An image is optional for an existing document, but zero is never an identity.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsValidUnsignedTarget => DocumentId > 0 && ImageId is not <= 0 && ContextId != Guid.Empty && !Signed;
}
/// <summary>One ordered multi-file capture; add-to-current must not retarget after asynchronous discovery.</summary>
public sealed record AcquisitionRequest(Guid IntentId, int ActorId, AcquisitionMode Mode,
    AcquisitionTarget? Target, ImmutableArray<IncomingFile> Files);
/// <summary>B13 integration consumer; preserves its real registration/authority/save result and owns no alternative store.</summary>
public interface IAcquisitionSaveConsumer
{
    /// <summary>Stable producer backend/actor scope for terminal proof; null keeps ordinary queries conservative.</summary>
    string? RecoveryAuthority => null;
    /// <summary>Rechecks actual target/actor authority, registers exact streams with B13, and saves all selected input.</summary>
    /// <remarks>Unknown/cancel/failure cannot authorize original deletion. Reads all borrows before returning.
    /// Native implementation supplies real EditingImportSelection/DocumentSaveRequest; no synthetic archive IDs.</remarks>
    ValueTask<DeliveryReceipt> ImportAsync(AcquisitionRequest request, ImmutableArray<IIncomingFileRead> sources, CancellationToken token);
    /// <summary>Queries B13's existing save authority for the original capture, without re-registering sources or saving again.</summary>
    /// <remarks>The default preserves Unknown until composition supplies an authoritative correlated recovery seam.
    /// No second save store is permitted; absence of a result cannot prove that the original import had no effect.</remarks>
    ValueTask<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token) =>
        ValueTask.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
    /// <summary>Opt-in original producer proof; ordinary implementations retain conservative query semantics.</summary>
    /// <remarks>Only an exact correlated terminal abort permits evidence. Cleanup debt remains observable and
    /// must be retried through the original owner; this call must never register inputs or submit a save.</remarks>
    async ValueTask<DeliveryReconciliation> ReconcileWithEvidenceAsync(AcquisitionRequest request, CancellationToken token) =>
        new(await ReconcileAsync(request, token).ConfigureAwait(false));
}

/// <summary>Finite all-source acquisition owner with per-intent duplicate protection and captured target semantics.</summary>
public sealed class AcquisitionWorkflow(IIncomingFileSource source, IAcquisitionSaveConsumer save, DeliveryCoordinator delivery)
{
    /// <summary>Queries only the original save intent; never reacquires input streams or calls ImportAsync.</summary>
    public Task<DeliveryReceipt> ReconcileAsync(AcquisitionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        string fingerprint;
        try { fingerprint = DocumentSaveAcquisitionCorrelation.Fingerprint(request); }
        catch (ArgumentException) { return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed)); }
        return delivery.ReconcileVerifiedAsync(request.IntentId, fingerprint,
            cancellation => save.ReconcileWithEvidenceAsync(request, cancellation), token, save.RecoveryAuthority);
    }
    /// <summary>Acquires every ready source before save; failures release prior holds and never submit partial input.</summary>
    public Task<DeliveryReceipt> ImportAsync(AcquisitionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.IntentId == Guid.Empty || request.ActorId <= 0 || !Enum.IsDefined(request.Mode) || request.Files.IsDefaultOrEmpty ||
            request.Files.Length > 100 || request.Files.Any(x => x is null || x.SourceId == Guid.Empty || x.Length <= 0) ||
            request.Files.Select(x => (x.SourceId, x.RelativeName)).Distinct().Count() != request.Files.Length ||
            request.Mode == AcquisitionMode.AddToCurrent && request.Target is not { IsValidUnsignedTarget: true } ||
            request.Mode == AcquisitionMode.NewDocument && request.Target is not null)
            return Task.FromResult(new DeliveryReceipt(request.IntentId, DeliveryState.NotStarted, DeliveryIssue.Invalid));
        var fingerprint = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(request)));
        return delivery.SendAsync(request.IntentId, fingerprint, PrepareAsync, SubmitAsync, token);

        async ValueTask<IPreparedDelivery> PrepareAsync(CancellationToken cancellation)
        {
            var held = new AcquisitionReads(request);
            try
            {
                foreach (var file in request.Files)
                {
                    for (int probe = 0; ; probe++)
                    {
                        try { held.Add(await source.OpenReadyAsync(file, cancellation).ConfigureAwait(false)); break; }
                        catch (DeliveryRefusalException refusal) when (refusal.Issue == DeliveryIssue.Busy && probe < 11)
                        { await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(1000, 100 * (probe + 1))), cancellation).ConfigureAwait(false); }
                    }
                }
                return held;
            }
            catch (Exception failure)
            {
                held.PreparationIssue = failure is DeliveryRefusalException refusal ? refusal.Issue :
                    failure is OperationCanceledException ? DeliveryIssue.Cancelled : DeliveryIssue.PreparationFailed;
                return held;
            }
        }
        ValueTask<DeliveryReceipt> SubmitAsync(IPreparedDelivery owner, CancellationToken cancellation) =>
            save.ImportAsync(request, ((AcquisitionReads)owner).Sources, cancellation);
    }

    private sealed class AcquisitionReads(AcquisitionRequest request) : IPreparedDelivery
    {
        private readonly List<IIncomingFileRead> held = [];
        public DeliveryIssue PreparationIssue { get; set; }
        public ImmutableArray<IIncomingFileRead> Sources => held.ToImmutableArray();
        public void Add(IIncomingFileRead file)
        {
            held.Add(file);
            if (file.File != request.Files[held.Count - 1] || !file.Content.CanRead || file.Content.CanWrite)
                throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        }
        public async ValueTask ReleaseAsync(CancellationToken token)
        {
            bool failed = false;
            for (int index = held.Count - 1; index >= 0; index--)
            {
                try { token.ThrowIfCancellationRequested(); await held[index].DisposeAsync().ConfigureAwait(false); held.RemoveAt(index); }
                catch { failed = true; }
            }
            if (failed) throw new IOException("Incoming source release is incomplete.");
        }
    }
}

/// <summary>Scanner page callback captures; simulator/device streams remain owned until importer completes.</summary>
public sealed record ScannerPage(int Number, Stream Content);
/// <summary>Device contract is explicitly unproven in legacy. Real implementations require a replacement specification.</summary>
public interface IScannerSource
{
    /// <summary>Produces at most the requested finite page count; disconnect/error/cancel yields no claimed full import.</summary>
    IAsyncEnumerable<ScannerPage> ScanAsync(int maximumPages, CancellationToken token);
}
