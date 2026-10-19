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
            IAsyncDisposable? replacementReservation = null;
            try
            {
                var current = await CurrentAsync(ct).ConfigureAwait(false);
                var decision = Review(current.State, request, existingOperation: false).Check(request);
                if (decision != DocumentSaveIssue.None) throw new DocumentSaveOperationException(decision);
                if (stage.Artifact.Format != request.Selection.Format) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                if (request.Intent.Mode == DocumentSaveMode.ReplaceImage && request.Source is EditingDocumentSaveSource editing)
                {
                    var registry = Volatile.Read(ref editingRegistry) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
                    replacementReservation = await registry.ReserveEditingReplacementAsync(editing, ct).ConfigureAwait(false);
                }
                if (request.Intent.PrintedFormId is { } form && request.Intent.DocumentId is { } target &&
                    current.State.Images.Any(value => value.Metadata.DocumentId == target && value.Metadata.PrintedFormId == form))
                {
                    var registry = Volatile.Read(ref editingRegistry) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
                    replacementReservation = await registry.ReservePrintedFormReplacementAsync(
                        StandSaveCatalogRepository.Facts(current.State, current.State.Documents.Single(value => value.Metadata.DocumentId == target)),
                        form, ct).ConfigureAwait(false);
                }
                var allocation = StandSaveCatalogAllocation.Allocate(current.State, request, stage);
                if (allocation.Operation.PrintedReplacement is not null)
                    repository.EnsurePublicationCapacity(PublishContent(allocation.Next, allocation.Operation));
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
                // Выделенные частные идентификаторы независимо наблюдались до отправки файла. Они допускают
                // точную сверку, но не утверждение успешного содержимого, откат, очистку или повторную отправку.
                throw new DocumentSaveDispatchException(observed);
            }
            finally
            {
                if (replacementReservation is not null)
                {
                    try { await replacementReservation.DisposeAsync().ConfigureAwait(false); }
                    catch when (observed is not null) { throw new DocumentSaveDispatchException(observed); }
                }
            }
        }, token);
    }

    /// <summary>Преобразует публикацию окончательного файла в одну условную версию документа, изображения и основного указателя; группу лиц не подтверждает.</summary>
    private StandSaveCatalog PublishContent(StandSaveCatalog state, StandCatalogOperation operation)
    {
        var intent = operation.Intent; var ids = operation.Identities; var artifact = operation.Stage.Artifact;
        DateTime now = NextTimestamp(state); var documents = state.Documents; var images = state.Images;
        var replacements = state.PrintedReplacements;
        DocumentMergeFacts? beforeReplacement = null;
        if (operation.PrintedReplacement is { } replacement)
        {
            var previous = state.Documents.Single(value => value.Metadata.DocumentId == ids.DocumentId);
            beforeReplacement = StandSaveCatalogRepository.Facts(state, previous);
            if (operation.PriorDocument is null || !previous.Metadata.HasSameRevision(operation.PriorDocument) ||
                replacement.MainImageId != previous.MainImageId ||
                !replacement.Images.SequenceEqual(images.Where(value => value.Metadata.DocumentId == ids.DocumentId)))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            images = images.Where(value => value.Metadata.DocumentId != ids.DocumentId || value.Metadata.PrintedFormId != intent.PrintedFormId).ToImmutableArray();
        }
        StandSavedDocument document;
        if (intent.Mode == DocumentSaveMode.NewDocument)
        {
            var type = Volatile.Read(ref directory).Types.Single(x => x.TypeId == intent.Properties.Values.TypeId);
            var values = intent.Properties.Values;
            // Часы и значения по умолчанию стенда являются явными данными имитатора, не воспроизведением внутреннего устройства серверных триггеров.
            var properties = new DocumentPropertySnapshot(ids.DocumentId, actorId, values,
                values.Date?.ToDateTime(TimeOnly.MinValue), actorId, actorId, now, now, [], [], false,
                type.HasCustomName, 0, DocumentPropertyFields.All);
            document = new(properties, ids.ImageId); documents = documents.Add(document);
        }
        else
        {
            document = documents.Single(x => x.Metadata.DocumentId == ids.DocumentId);
            var properties = document.Metadata with { ModifiedAt = now, ModifiedBy = actorId };
            int? main = document.MainImageId;
            if (beforeReplacement is not null && main is { } removed && !images.Any(value => value.Metadata.ImageId == removed))
                main = images.Where(value => value.Metadata.DocumentId == ids.DocumentId).OrderBy(value => value.Metadata.SavedAt)
                    .ThenBy(value => value.Metadata.ImageId).Select(value => (int?)value.Metadata.ImageId).FirstOrDefault();
            document = document with { Metadata = properties, MainImageId = main is null || intent.MakeMain ? ids.ImageId : main };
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
        if (beforeReplacement is not null)
        {
            var proof = new StandPrintedReplacement(operation.OperationId, intent.PrintedFormId!.Value, beforeReplacement.Properties,
                beforeReplacement.Images, beforeReplacement.MainImageId, document.Metadata,
                images.Where(value => value.Metadata.DocumentId == ids.DocumentId).Select(value => value.Metadata).ToImmutableArray(),
                document.MainImageId, ids.ImageId, intent.MakeMain, now);
            replacements = replacements.Add(proof);
        }
        return state with
        {
            Revision = checked(state.Revision + 1),
            Documents = documents,
            Images = images,
            PrintedReplacements = replacements,
            Operations = state.Operations.SetItem(Index(state.Operations, x => x.OperationId == operation.OperationId),
                operation with { Phase = StandCatalogSavePhase.FileCommitted })
        };
    }

    /// <summary>Находит только точную устойчивую операцию; названия, угаданные идентификаторы и совпадение количества байтов не используются.</summary>
    private static StandCatalogOperation RequireOperation(StandSaveCatalog state, Guid operationId) =>
        state.Operations.SingleOrDefault(x => x.OperationId == operationId) ?? throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);

    /// <summary>Находит уже проверенный ограниченный закрытый идентификатор неизменной замены без создания дополнительного массива.</summary>
    private static int Index<T>(ImmutableArray<T> values, Func<T, bool> predicate)
    {
        for (int index = 0; index < values.Length; index++) if (predicate(values[index])) return index;
        throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    }

    /// <summary>Обеспечивает отдельную полную закрытую версию аудита даже для быстрого одинакового сохранения.</summary>
    private static DateTime NextTimestamp(StandSaveCatalog state)
    {
        DateTime latest = state.Documents.Select(x => x.Metadata.ModifiedAt).Concat(state.Images.Select(x => x.Metadata.ModifiedAt)).DefaultIfEmpty(DateTime.MinValue).Max();
        DateTime now = DateTime.UtcNow;
        return latest >= now ? latest.AddTicks(1) : now;
    }
}
