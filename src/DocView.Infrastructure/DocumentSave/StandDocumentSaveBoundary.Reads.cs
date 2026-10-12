using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary : IDocumentPageRotationReader
{
    /// <inheritdoc />
    public Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token)
    {
        // Stand images have physical baked rotations only; this fixture has no separate stored view rotation.
        token.ThrowIfCancellationRequested();
        if (imageId <= 0 || pages.Count > ThumbnailImageLoad.MaximumBatch || pages.Any(x => x < 0)) throw new ArgumentException("Invalid rotation batch.");
        return Task.FromResult<IReadOnlyDictionary<int, int>>(pages.Distinct().ToDictionary(x => x, _ => 0));
    }
    /// <summary>Reads a bounded private document list for the explicit stand browser; no document bytes or thumbnails.</summary>
    public Task<ImmutableArray<DocumentPropertySnapshot>> ReadDocumentsAsync(SimulatorDocumentContext origin, CancellationToken token) =>
        OwnedAsync("ReadDocuments", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            return current.State.Documents.Select(x => x.Metadata).OrderByDescending(x => x.SavedAt).ThenByDescending(x => x.DocumentId).ToImmutableArray();
        }, token);
    /// <summary>Reads a current stand property baseline only after exact catalog-origin and actor checks.</summary>
    public Task<DocumentPropertySnapshot?> ReadPropertiesAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync<DocumentPropertySnapshot?>("ReadProperties", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            return current.State.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId)?.Metadata;
        }, token);

    /// <summary>Reads lazy stand content metadata without opening files, generating thumbnails or copying page rasters.</summary>
    Task<DocumentContentSnapshot?> IDocumentContentReader.ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync<DocumentContentSnapshot?>("ReadContent", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            var document = current.State.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId);
            return document is null ? null : new(documentId, document.MainImageId, document.Metadata.HasElectronicData,
                current.State.Images.Where(x => x.Metadata.DocumentId == documentId).Select(x => x.Metadata).ToArray());
        }, token);

    /// <inheritdoc />
    public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext origin, int documentId, int imageId, int pageIndex, CancellationToken token) =>
        OwnedAsync<DocumentImagePage?>("ReadPage", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == imageId && x.Metadata.DocumentId == documentId)?.Metadata;
            return image is null || pageIndex < 0 || pageIndex >= image.Pages ? null : new(image, 0);
        }, token);

    /// <summary>Returns only a configured standalone copy; operation naming remains the stand source resolver's responsibility.</summary>
    Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext origin, int documentId, int imageId, CancellationToken token) =>
        OwnedAsync<IReadOnlyList<ArchiveImageLocation>?>("ReadLocation", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            return current.State.Images.Any(x => x.Metadata.ImageId == imageId && x.Metadata.DocumentId == documentId)
                ? [new ArchiveImageLocation(archiveId, "Стенд сохранения", standRoot, true)] : [];
        }, token);

    /// <summary>Resolves only exact current standalone content for B12 immutable copying; caller must validate its copied digest and recheck.</summary>
    /// <remarks>No raw path leaves Infrastructure. The source is immutable operation content, not a name/date match;
    /// archive pointer changes or property/rights changes invalidate the subsequent full recheck.</remarks>
    internal Task<StandEditingSource> ResolveEditingSourceAsync(DocumentEditingAccess access, CancellationToken token) =>
        ReadSourceBindingAsync(access, verifyOwnership: true, token);

    /// <summary>Reads only current private binding after an already verified working-copy import; creates no content proof by itself.</summary>
    internal Task<StandEditingSource> ReadEditingSourceBindingAsync(DocumentEditingAccess access, CancellationToken token) =>
        ReadSourceBindingAsync(access, verifyOwnership: false, token);

    /// <summary>Shares exact source/rights lookup; only initial working-copy admission also observes the canonical ownership/file.</summary>
    private Task<StandEditingSource> ReadSourceBindingAsync(DocumentEditingAccess access, bool verifyOwnership, CancellationToken token) =>
        OwnedAsync("ResolveSource", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, access.Origin);
            var properties = RequireDocument(current.State, access.Properties.DocumentId);
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == access.Image.ImageId);
            if (image is null || image.Metadata != access.Image || !properties.HasSameRevision(access.Properties))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var operation = RequireOperation(current.State, image.OperationId);
            _ = CurrentContent(current.State, operation, requireCompletionProof: false);
            if (verifyOwnership) await files.VerifyAsync(operation.OperationId, operation.Stage, ct).ConfigureAwait(false);
            return new StandEditingSource(files.ResolveForReopen(operation.OperationId, operation.Stage), operation.Stage.Artifact, image.OperationId);
        }, token);

    /// <summary>Rechecks full current rights/property/image/pointer facts after immutable copying, without another full hash pass.</summary>
    internal Task<bool> RecheckEditingSourceAsync(DocumentEditingAccess access, StandEditingSource expected, CancellationToken token) =>
        OwnedAsync("RecheckSource", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, access.Origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return false;
            var properties = RequireDocument(current.State, access.Properties.DocumentId);
            var image = current.State.Images.SingleOrDefault(x => x.Metadata.ImageId == access.Image.ImageId);
            if (image is null || image.Metadata != access.Image || image.OperationId != expected.OperationId || !properties.HasSameRevision(access.Properties)) return false;
            var operation = RequireOperation(current.State, image.OperationId);
            _ = CurrentContent(current.State, operation, requireCompletionProof: false);
            return operation.Stage.Artifact == expected.Artifact && files.ResolveForReopen(operation.OperationId, operation.Stage) == expected.Path;
        }, token);

    /// <summary>Checks current private directory facts for a stand-only property-read/review service, never native writes.</summary>
    internal async Task<DocumentPropertyFacts?> ReadPropertyFactsAsync(DocumentReadContext origin, int documentId, DocumentPropertyDraft draft, CancellationToken token)
    {
        if (await ReadPropertiesAsync(origin, documentId, token).ConfigureAwait(false) is null) return null;
        var facts = Volatile.Read(ref directory);
        var type = facts.Types.SingleOrDefault(x => x.TypeId == draft.Values.TypeId);
        return !facts.ActorEnabled || type is null ? null : new(type.TypeId, type.HasCustomName, type.CountryConfirmationRequired,
            !draft.EditablePersonIds.IsDefault && draft.EditablePersonIds.All(facts.VisiblePersonIds.Contains));
    }
}

/// <summary>Private standalone source binding; no pathname, digest or catalog authority appears in record formatting.</summary>
internal sealed record StandEditingSource(string Path, DocumentSaveArtifact Artifact, Guid OperationId)
{
    public override string ToString() => nameof(StandEditingSource);
}

/// <summary>Explicit read-only stand property adapter for B12 access checks; does not authorize native or simulated B11 mutations.</summary>
internal sealed class StandDocumentSavePropertyReader(StandDocumentSaveBoundary owner) : IDocumentPropertyStore
{
    public Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext context, int documentId, CancellationToken token) => owner.ReadPropertiesAsync(context, documentId, token);
    public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext context, int documentId, DocumentPropertyDraft draft, CancellationToken token) =>
        owner.ReadPropertyFactsAsync(context, documentId, draft, token);
    /// <summary>Rejects a miswired mutation before IO; this adapter exists solely for independent stand baseline reads.</summary>
    public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext context, DocumentPropertyReview review, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); return Task.FromResult(new DocumentPropertyWrite(DocumentPropertyWriteOutcome.Denied));
    }
}
