using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider
{
    /// <summary>Copies only a trusted store-verified companion path into a new independently guarded provider artifact.</summary>
    /// <remarks>Called internally by ProcessDocumentSaveArtifactStore while its bounded copy gate is held;
    /// no UI path/picker ticket is manufactured. Existing worker preparation rechecks exact format, pages,
    /// bytes and hash, and owns partial cleanup on error. Caller owns the returned newly registered lease.</remarks>
    internal Task<DocView.Application.IEditingArtifactLease> OpenSaveCompanionAsync(string path,
        DocumentSaveArtifact artifact, CancellationToken token)
    {
        artifact.Validate();
        return RunPreparationAsync(ct => PrepareOneAsync(path, artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF",
            artifact.Bytes, artifact.Pages, ct, artifact.Sha256), token);
    }
    /// <summary>Lends one exact sealed native output to an isolated durable-copy process without transferring source ownership.</summary>
    /// <remarks>Called only by ProcessDocumentSaveArtifactStore after B13 preparation. The existing reader gate
    /// protects the source through actual worker exit; closing the provider/lease cancels and drains that reader.
    /// Metadata/token/format must match this provider's registered lease; no UI path or arbitrary source is accepted.
    /// The persistent copy belongs to the separate save store and survives temporary provider disposal.</remarks>
    internal async Task RetainSaveArtifactAsync(string durableRoot, Guid operationId, DocumentSaveArtifact artifact, CancellationToken token)
    {
        artifact.Validate(); _ = PrivateSaveArtifactProtocol.ValidateRoot(durableRoot);
        ArtifactLease lease; PrivateArtifactCleanupRequest source;
        string format = artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF";
        lock (resourcesSync)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (!leases.TryGetValue(artifact.Token, out lease!) || !targets.TryGetValue(artifact.Token, out source!) ||
                lease.SourceFormat != format || lease.PreferredOutput != artifact.Format || lease.NativePages.Length != artifact.Pages ||
                lease.Bytes != artifact.Bytes || !string.Equals(lease.Sha256, artifact.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Save artifact is not this provider's sealed output.");
        }
        bool reading = false;
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetimeToken, lease.ReaderLifetime, limit.Token);
        try
        {
            await lease.EnterReaderAsync(linked.Token).ConfigureAwait(false); reading = true;
            if (!lease.HasReadGuard) throw new InvalidDataException("Save artifact source seal is unavailable.");
            var descriptor = new PrivateSaveArtifactDescriptor(artifact.Token, format, artifact.Pages, artifact.Bytes, artifact.Sha256);
            await worker.SaveArtifactAsync(new(durableRoot, "Copy", operationId, descriptor, source.Workspace), linked.Token).ConfigureAwait(false);
        }
        finally { if (reading) lease.ExitReader(); }
    }
}
