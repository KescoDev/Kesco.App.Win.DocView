using System.Collections.Immutable;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    /// <summary>Проверяет будущую полную публикацию содержимого и истории до выделения идентификаторов и отправки файлов.</summary>
    /// <remarks>Small fixed headroom covers timestamp serialization precision; actual write still checks
    /// the exact payload independently. No serialization bytes or requisites enter diagnostics.</remarks>
    internal void EnsurePublicationCapacity(StandSaveCatalog prospective)
    {
        Validate(prospective);
        if (Utf8.GetByteCount(JsonSerializer.Serialize(prospective, Json)) > PrivateStandCatalogProtocol.MaximumPayloadBytes - 512)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
    }

    /// <summary>Проверяет неизменных зафиксированных прежних владельцев и исторические замены без выдачи текущих полномочий изменения.</summary>
    private void ValidatePrintedReplacements(StandSaveCatalog state)
    {
        Bound(state.PrintedReplacements, MaximumOperations);
        if (state.PrintedReplacements.Any(value => value.OperationId == Guid.Empty) ||
            state.PrintedReplacements.Select(value => value.OperationId).Distinct().Count() != state.PrintedReplacements.Length)
            throw new InvalidDataException("Invalid printed replacement identities.");
        var operations = state.Operations.ToDictionary(value => value.OperationId);
        var currentIds = state.Images.Select(value => value.Metadata.ImageId).ToHashSet();
        var histories = state.PrintedReplacements.ToDictionary(value => value.OperationId);
        foreach (var operation in state.Operations)
        {
            if (operation.PrintedReplacement is not { } capture)
            {
                if (histories.ContainsKey(operation.OperationId)) throw new InvalidDataException("Uncaptured printed replacement history.");
                continue;
            }
            Bound(capture.Images, MaximumImages);
            foreach (var image in capture.Images) { ArgumentNullException.ThrowIfNull(image.Metadata); Image(image.Metadata); }
            if (operation.Intent.Mode != DocumentSaveMode.PrintedForm || operation.Intent.PrintedFormId is not { } form ||
                operation.PriorDocument is null || capture.Images.Any(value => value.Metadata.DocumentId != operation.Identities.DocumentId))
                throw new InvalidDataException("Invalid printed replacement capture.");
            var before = new DocumentMergeFacts(new SimulatorDocumentContext(state.CatalogId, actorId), operation.PriorDocument,
                capture.Images.Select(value => value.Metadata).ToImmutableArray(), capture.MainImageId);
            if (DocumentPrintedFormReplacementRules.Review(before, form) != DocumentArchiveMutationIssue.None)
                throw new InvalidDataException("Printed replacement capture fails source rules.");
            foreach (var image in capture.Images)
                if (!operations.TryGetValue(image.OperationId, out var owner) || owner.Phase != StandCatalogSavePhase.Finalized ||
                    owner.Identities.DocumentId != image.Metadata.DocumentId || owner.Identities.ImageId != image.Metadata.ImageId ||
                    owner.Stage.Artifact.Pages != image.Metadata.Pages || owner.Stage.Artifact.Bytes != image.Metadata.Bytes ||
                    image.Metadata.Format != (owner.Stage.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF"))
                    throw new InvalidDataException("Captured printed target lost actual historical content ownership.");
            if (operation.Phase == StandCatalogSavePhase.Reserved)
            {
                if (histories.ContainsKey(operation.OperationId)) throw new InvalidDataException("Reserved replacement claims completion.");
                continue;
            }
            if (!histories.TryGetValue(operation.OperationId, out var proof)) throw new InvalidDataException("Missing printed replacement history.");
            Property(proof.BeforeProperties); Property(proof.AfterProperties);
            Bound(proof.BeforeImages, MaximumImages); Bound(proof.AfterImages, MaximumImages);
            foreach (var image in proof.BeforeImages.Concat(proof.AfterImages)) Image(image);
            var receipt = PrintedReplacementReceipt(state, proof); receipt.Validate();
            var created = proof.AfterImages.Single(value => value.ImageId == proof.NewImageId);
            if (!receipt.Before.HasSameRevision(before) || proof.FormId != form || proof.NewImageId != operation.Identities.ImageId ||
                proof.MakeMain != operation.Intent.MakeMain || created.Bytes != operation.Stage.Artifact.Bytes ||
                created.Pages != operation.Stage.Artifact.Pages || created.OriginalStorageId != (operation.Intent.OriginalStorageId ?? 0) ||
                created.Format != (operation.Stage.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF") ||
                proof.BeforeImages.Where(value => value.PrintedFormId == form).Any(value => currentIds.Contains(value.ImageId)))
                throw new InvalidDataException("Printed replacement proof differs from captured intent or resurrects content.");
        }
        if (histories.Keys.Any(id => !operations.ContainsKey(id))) throw new InvalidDataException("Orphan printed replacement history.");
        var removedIds = new HashSet<int>(state.DeletedImages.Select(value => value.ImageId));
        foreach (var proof in state.PrintedReplacements)
            foreach (var image in proof.BeforeImages.Where(value => value.PrintedFormId == proof.FormId))
                if (!removedIds.Add(image.ImageId)) throw new InvalidDataException("Image has more than one historical removal proof.");
    }

    /// <summary>Сохраняет всю прежнюю историю и требует точного соответствия нового подтверждения той же публикации полной записи.</summary>
    private static void PreservePrintedReplacements(StandSaveCatalog before, StandSaveCatalog after)
    {
        var histories = after.PrintedReplacements.ToDictionary(value => value.OperationId);
        foreach (var old in before.PrintedReplacements)
            if (!histories.TryGetValue(old.OperationId, out var preserved) || JsonSerializer.Serialize(old, Json) != JsonSerializer.Serialize(preserved, Json))
                throw new InvalidDataException("Printed replacement history changed or disappeared.");
        var existing = before.PrintedReplacements.Select(value => value.OperationId).ToHashSet();
        foreach (var proof in after.PrintedReplacements.Where(value => !existing.Contains(value.OperationId)))
        {
            var oldDocument = before.Documents.SingleOrDefault(value => value.Metadata.DocumentId == proof.BeforeProperties.DocumentId);
            var newDocument = after.Documents.SingleOrDefault(value => value.Metadata.DocumentId == proof.AfterProperties.DocumentId);
            var operation = before.Operations.SingleOrDefault(value => value.OperationId == proof.OperationId);
            var receipt = PrintedReplacementReceipt(after, proof);
            if (oldDocument is null || newDocument is null || operation is not { Phase: StandCatalogSavePhase.Reserved, PrintedReplacement: not null } ||
                !receipt.Before.HasSameRevision(Facts(before, oldDocument)) || !receipt.After.HasSameRevision(Facts(after, newDocument)) ||
                !operation.PrintedReplacement.Images.SequenceEqual(before.Images.Where(value => value.Metadata.DocumentId == operation.Identities.DocumentId)))
                throw new InvalidDataException("New printed replacement proof differs from actual publication.");
        }
    }

    /// <summary>Сопоставляет проверенную идентичность внешнего каталога; сериализованная история не содержит абстрактный источник чтения.</summary>
    internal static DocumentPrintedFormReplacementReceipt PrintedReplacementReceipt(StandSaveCatalog state, StandPrintedReplacement proof) =>
        new(proof.OperationId, proof.FormId,
            new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), proof.BeforeProperties, proof.BeforeImages, proof.BeforeMainImageId),
            new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), proof.AfterProperties, proof.AfterImages, proof.AfterMainImageId),
            proof.NewImageId, proof.MakeMain, proof.ReplacedAt);
}
