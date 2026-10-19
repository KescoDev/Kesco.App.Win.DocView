using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Закрытое сопоставление идентификаторов и намерения после отдельного допуска до публикации окончательного файла.</summary>
/// <remarks>No IO or native capability is granted here. The caller must durably CAS Next through the repository
/// before dispatch. Existing operation IDs never allocate again; whole source/target revisions and catalog origins
/// are pinned, not inferred from matching integer IDs. Directory/confirmation/signature policy belongs to admission.</remarks>
internal static class StandSaveCatalogAllocation
{
    /// <summary>Выделяет фактические закрытые идентификаторы и фиксирует одну неповторяемую операцию; видимые документ и изображение ещё не создаются.</summary>
    internal static StandCatalogAllocation Allocate(StandSaveCatalog current, DocumentSaveRequest request, DocumentSaveStage stage)
    {
        request.Validate(); stage.Artifact.Validate();
        if (request.ActorId != current.ActorId || request.Intent.ArchiveId != current.ArchiveId || stage.ArchiveId != current.ArchiveId ||
            stage.Token == Guid.Empty) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (current.Operations.Any(x => x.OperationId == request.OperationId)) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        if (current.Revision == long.MaxValue || current.Operations.Length >= StandSaveCatalogRepository.MaximumOperations)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        if (request.DestinationOrigin is not null) Origin(current, request.DestinationOrigin);
        DocumentPropertySnapshot? target = null;
        if (request.Intent.DocumentId is { } targetId)
        {
            target = current.Documents.SingleOrDefault(x => x.Metadata.DocumentId == targetId)?.Metadata;
            if (target is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (request.DestinationBaseline is null || !target.HasSameRevision(request.DestinationBaseline))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        }
        StandCatalogSource? source = null;
        DocumentImageMetadata? priorImage = null;
        if (request.Source.CapturedEditingBaseline() is { } editing)
        {
            Origin(current, editing.Origin);
            var actualImage = current.Images.SingleOrDefault(x => x.Metadata.ImageId == editing.Image.ImageId)?.Metadata;
            var actualProperties = current.Documents.SingleOrDefault(x => x.Metadata.DocumentId == editing.Properties.DocumentId)?.Metadata;
            if (actualImage is null || actualProperties is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (actualImage != editing.Image || !actualProperties.HasSameRevision(editing.Properties) ||
                actualImage.DocumentId != actualProperties.DocumentId) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            source = new(current.CatalogId, actualImage, actualProperties);
            if (request.Intent.Mode == DocumentSaveMode.ReplaceImage) priorImage = actualImage;
        }
        int documentId = request.Intent.DocumentId ?? current.NextDocumentId;
        int imageId = request.Intent.ImageId ?? current.NextImageId;
        bool createDocument = request.Intent.Mode == DocumentSaveMode.NewDocument;
        bool createImage = request.Intent.Mode != DocumentSaveMode.ReplaceImage;
        int reservedDocuments = current.Operations.Count(x => x.Phase == StandCatalogSavePhase.Reserved && x.Intent.Mode == DocumentSaveMode.NewDocument);
        int reservedImages = current.Operations.Count(x => x.Phase == StandCatalogSavePhase.Reserved && x.Intent.Mode != DocumentSaveMode.ReplaceImage);
        if (createDocument && (current.NextDocumentId == int.MaxValue || current.Documents.Length + reservedDocuments >= StandSaveCatalogRepository.MaximumDocuments) ||
            createImage && (current.NextImageId == int.MaxValue || current.Images.Length + reservedImages >= StandSaveCatalogRepository.MaximumImages))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var links = ImmutableArray.CreateBuilder<StandCatalogLinkIntent>(request.Links.Length);
        foreach (var link in request.Links)
        {
            Origin(current, link.Target.Origin);
            var actual = current.Documents.SingleOrDefault(x => x.Metadata.DocumentId == link.Target.DocumentId)?.Metadata;
            if (actual is null) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (actual.DocumentId == documentId || !actual.HasSameRevision(link.Baseline)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            links.Add(new(actual.DocumentId, actual, link.Direction, link.FieldId));
        }
        if (links.Select(x => (x.TargetId, x.Direction, x.FieldId)).Distinct().Count() != links.Count)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
        var operation = new StandCatalogOperation(request.OperationId, new(documentId, imageId), stage, request.Intent,
            StandCatalogSavePhase.Reserved, request.Required, DocumentSaveRequiredSteps.None, target, priorImage, source,
            links.ToImmutable(), request.Fax, new(null, ImmutableArray<StandCatalogLink>.Empty, null))
        {
            FaxSourceId = request.Source.CapturedAcquisition()?.SourceId,
            PrintedReplacement = request.Intent.PrintedFormId is { } form &&
                current.Images.Any(value => value.Metadata.DocumentId == documentId && value.Metadata.PrintedFormId == form)
                ? new(current.Images.Where(value => value.Metadata.DocumentId == documentId).ToImmutableArray(),
                    current.Documents.Single(value => value.Metadata.DocumentId == documentId).MainImageId) : null
        };
        var next = current with
        {
            Revision = current.Revision + 1,
            NextDocumentId = createDocument ? checked(current.NextDocumentId + 1) : current.NextDocumentId,
            NextImageId = createImage ? checked(current.NextImageId + 1) : current.NextImageId,
            Operations = current.Operations.Add(operation)
        };
        return new(next, operation);
    }

    /// <summary>Отклоняет реальные и чужие каталоги даже при совпадении всех числовых идентификаторов документов.</summary>
    private static void Origin(StandSaveCatalog current, DocumentReadContext origin)
    {
        if (origin is not SimulatorDocumentContext value || value.CatalogId != current.CatalogId || value.ActorId != current.ActorId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
    }
}

/// <summary>Неопубликованная следующая закрытая версия и фактически выделенная операция; вызывающая сторона выполняет устойчивую условную замену до отправки файла.</summary>
internal sealed record StandCatalogAllocation(StandSaveCatalog Next, StandCatalogOperation Operation)
{
    public override string ToString() => nameof(StandCatalogAllocation);
}
