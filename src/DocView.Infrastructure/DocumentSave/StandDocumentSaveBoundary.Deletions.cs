using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentMergeFacts?> ReadDeletionFactsAsync(DocumentReadContext origin, int documentId, CancellationToken token) =>
        OwnedAsync<DocumentMergeFacts?>("ReadDeletionFacts", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return null;
            var document = current.State.Documents.SingleOrDefault(x => x.Metadata.DocumentId == documentId);
            return document is null ? null : StandSaveCatalogRepository.Facts(current.State, document);
        }, token);

    /// <inheritdoc />
    public Task<DocumentImageDeletionResult> DeleteImageOnceAsync(DocumentImageDeletionRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate();
        return OwnedAsync("DeleteImage", request.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); var state = current.State; RequireOrigin(state, request.Original.Origin);
            if (!Volatile.Read(ref directory).ActorEnabled) return Reject(DocumentSaveIssue.Denied);
            var prior = state.DeletedImages.SingleOrDefault(x => x.OperationId == request.OperationId);
            if (prior is not null)
            {
                var retained = StandSaveCatalogRepository.DeletionReceipt(state, prior);
                return retained.ImageId == request.ImageId && retained.Before.HasSameRevision(request.Original)
                    ? Complete(retained) : Reject(DocumentSaveIssue.InvalidReceipt);
            }
            if (state.Operations.Any(x => x.OperationId == request.OperationId)) return Reject(DocumentSaveIssue.InvalidReceipt);
            var document = state.Documents.SingleOrDefault(x => x.Metadata.DocumentId == request.Original.Properties.DocumentId);
            if (document is null) return Reject(DocumentSaveIssue.Denied);
            var facts = StandSaveCatalogRepository.Facts(state, document);
            if (!facts.HasSameRevision(request.Original)) return Reject(DocumentSaveIssue.Conflict);
            if (DocumentMergeRules.ReviewImageDeletion(facts, request.ImageId) != DocumentArchiveMutationIssue.None ||
                state.Faxes.Any(x => x.ImageId == request.ImageId)) return Reject(DocumentSaveIssue.Denied);
            if (state.Operations.Any(x => x.Identities.DocumentId == document.Metadata.DocumentId && x.Phase != StandCatalogSavePhase.Finalized) ||
                state.DeletedImages.Length >= StandSaveCatalogRepository.MaximumOperations || state.Revision == long.MaxValue)
                return Reject(DocumentSaveIssue.Busy);
            var image = state.Images.Single(x => x.Metadata.ImageId == request.ImageId);
            var remaining = state.Images.Remove(image);
            int? main = document.MainImageId != request.ImageId ? document.MainImageId :
                remaining.Where(x => x.Metadata.DocumentId == document.Metadata.DocumentId).OrderBy(x => x.Metadata.SavedAt)
                    .ThenBy(x => x.Metadata.ImageId).Select(x => (int?)x.Metadata.ImageId).FirstOrDefault();
            DateTime now = NextTimestamp(state);
            var after = document with { MainImageId = main, Metadata = document.Metadata with { ModifiedBy = actorId, ModifiedAt = now } };
            var afterImages = remaining.Where(x => x.Metadata.DocumentId == document.Metadata.DocumentId).Select(x => x.Metadata).ToImmutableArray();
            var proof = new StandDeletedImage(request.OperationId, request.ImageId, image.OperationId, facts.Properties, facts.Images,
                facts.MainImageId, after.Metadata, afterImages, main, now);
            var next = state with
            {
                Revision = state.Revision + 1,
                Images = remaining,
                Documents = state.Documents.Replace(document, after),
                DeletedImages = state.DeletedImages.Add(proof)
            };
            await FaultAsync(StandSaveFaultPoint.ImageDeleteBeforePublish, request.OperationId, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            if (!Volatile.Read(ref directory).ActorEnabled) return Reject(DocumentSaveIssue.Denied);
            _ = await repository.WriteObservedAsync(current, next, ct).ConfigureAwait(false);
            await FaultAsync(StandSaveFaultPoint.ImageDeleteAfterPublish, request.OperationId, ct).ConfigureAwait(false);
            // Физический архивный файл, резервная копия, свидетельство прежнего сохранения и источник получения не удаляются.
            return Complete(StandSaveCatalogRepository.DeletionReceipt(next, proof));

            DocumentImageDeletionResult Reject(DocumentSaveIssue issue) => new(request.OperationId, Backend, DocumentImageDeletionOutcome.Rejected, issue);
            DocumentImageDeletionResult Complete(DocumentImageDeletionReceipt proof) => new(request.OperationId, Backend,
                DocumentImageDeletionOutcome.Completed, DocumentSaveIssue.None, proof);
        }, token);
    }

    /// <inheritdoc />
    public Task<DocumentImageDeletionReceipt?> RecoverImageDeletionAsync(DocumentReadContext origin, Guid operationId, CancellationToken token) =>
        OwnedAsync<DocumentImageDeletionReceipt?>("RecoverImageDeletion", operationId, async ct =>
        {
            if (operationId == Guid.Empty) throw new ArgumentException("Invalid deletion operation identity.");
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var proof = current.State.DeletedImages.SingleOrDefault(x => x.OperationId == operationId);
            return proof is null ? null : StandSaveCatalogRepository.DeletionReceipt(current.State, proof);
        }, token);
}
