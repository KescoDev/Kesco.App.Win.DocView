using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(stage); stage.Artifact.Validate();
        return OwnedAsync("Dispatch", request.OperationId, async ct =>
        {
            DocumentSaveIdentities? observed = null;
            try
            {
                var current = await CurrentAsync(ct).ConfigureAwait(false);
                var decision = Review(current.State, request, existingOperation: false).Check(request);
                if (decision != DocumentSaveIssue.None) throw new DocumentSaveOperationException(decision);
                if (stage.Artifact.Format != request.Selection.Format) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                var allocation = StandSaveCatalogAllocation.Allocate(current.State, request, stage);
                current = await repository.WriteObservedAsync(current, allocation.Next, ct).ConfigureAwait(false);
                observed = allocation.Operation.Identities;
                ct.ThrowIfCancellationRequested();
                await FaultAsync(StandSaveFaultPoint.CatalogReserved, request.OperationId, ct).ConfigureAwait(false);
                await files.PublishAsync(request.OperationId, stage, ct).ConfigureAwait(false);
                await FaultAsync(StandSaveFaultPoint.FilePublished, request.OperationId, ct).ConfigureAwait(false);
                current = await CurrentAsync(ct).ConfigureAwait(false);
                var operation = RequireOperation(current.State, request.OperationId);
                if (operation.Phase != StandCatalogSavePhase.Reserved || operation.Identities != observed || operation.Stage != stage)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                decision = Review(current.State, request, existingOperation: true).Check(request);
                if (decision != DocumentSaveIssue.None) throw new DocumentSaveOperationException(decision);
                var next = PublishContent(current.State, operation);
                _ = await repository.WriteObservedAsync(current, next, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                await FaultAsync(StandSaveFaultPoint.CatalogPublished, request.OperationId, ct).ConfigureAwait(false);
                return new DocumentSaveDispatchResult(observed, false);
            }
            catch when (observed is not null)
            {
                // Allocated private identities were independently observed before file dispatch. They permit
                // exact reconciliation, never a content-success claim, rollback, cleanup or another dispatch.
                throw new DocumentSaveDispatchException(observed);
            }
        }, token);
    }

    /// <summary>Maps canonical file publication into one conditional document/image/main revision; no person group is claimed.</summary>
    private StandSaveCatalog PublishContent(StandSaveCatalog state, StandCatalogOperation operation)
    {
        var intent = operation.Intent; var ids = operation.Identities; var artifact = operation.Stage.Artifact;
        DateTime now = NextTimestamp(state); var documents = state.Documents; var images = state.Images;
        StandSavedDocument document;
        if (intent.Mode == DocumentSaveMode.NewDocument)
        {
            var type = Volatile.Read(ref directory).Types.Single(x => x.TypeId == intent.Properties.Values.TypeId);
            var values = intent.Properties.Values;
            // Stand clock/defaults are explicit simulator facts, not a reproduction of server trigger internals.
            var properties = new DocumentPropertySnapshot(ids.DocumentId, actorId, values,
                values.Date?.ToDateTime(TimeOnly.MinValue), actorId, actorId, now, now, [], [], false,
                type.HasCustomName, 0, DocumentPropertyFields.All);
            document = new(properties, ids.ImageId); documents = documents.Add(document);
        }
        else
        {
            document = documents.Single(x => x.Metadata.DocumentId == ids.DocumentId);
            var properties = document.Metadata with { ModifiedAt = now, ModifiedBy = actorId };
            document = document with { Metadata = properties, MainImageId = document.MainImageId is null || intent.MakeMain ? ids.ImageId : document.MainImageId };
            documents = documents.SetItem(Index(documents, x => x.Metadata.DocumentId == ids.DocumentId), document);
        }
        DocumentImageMetadata image;
        string format = artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF";
        if (intent.Mode == DocumentSaveMode.ReplaceImage)
        {
            var previous = operation.PriorImage ?? throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            image = previous with { ModifiedAt = now, ModifiedBy = actorId, Format = format, Pages = artifact.Pages, Bytes = artifact.Bytes };
            images = images.SetItem(Index(images, x => x.Metadata.ImageId == ids.ImageId), new(image, operation.OperationId));
        }
        else
        {
            image = new(ids.ImageId, ids.DocumentId, now, actorId, now, actorId, intent.OriginalStorageId ?? 0, now, actorId,
                format, artifact.Pages, artifact.Bytes, intent.PrintedFormId, intent.PrintedFormId is null ? "" : "Печатная форма");
            images = images.Add(new(image, operation.OperationId));
        }
        return state with
        {
            Revision = checked(state.Revision + 1),
            Documents = documents,
            Images = images,
            Operations = state.Operations.SetItem(Index(state.Operations, x => x.OperationId == operation.OperationId),
                operation with { Phase = StandCatalogSavePhase.FileCommitted })
        };
    }

    /// <summary>Finds only an exact durable operation; titles, guessed identities and matching byte counts are never used.</summary>
    private static StandCatalogOperation RequireOperation(StandSaveCatalog state, Guid operationId) =>
        state.Operations.SingleOrDefault(x => x.OperationId == operationId) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);

    /// <summary>Locates an already validated bounded private identity for immutable replacement, without materializing another array.</summary>
    private static int Index<T>(ImmutableArray<T> values, Func<T, bool> predicate)
    {
        for (int index = 0; index < values.Length; index++) if (predicate(values[index])) return index;
        throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    }

    /// <summary>Ensures even a rapid identical save produces a distinct full private audit revision.</summary>
    private static DateTime NextTimestamp(StandSaveCatalog state)
    {
        DateTime latest = state.Documents.Select(x => x.Metadata.ModifiedAt).Concat(state.Images.Select(x => x.Metadata.ModifiedAt)).DefaultIfEmpty(DateTime.MinValue).Max();
        DateTime now = DateTime.UtcNow;
        return latest >= now ? latest.AddTicks(1) : now;
    }
}
