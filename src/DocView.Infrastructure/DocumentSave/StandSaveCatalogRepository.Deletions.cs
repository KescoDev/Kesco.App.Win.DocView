using System.Collections.Immutable;
using System.Text.Json;
using DocView.Domain;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    /// <summary>Проверяет историческое владение удалением и запрещает восстановление уже удалённого идентификатора.</summary>
    private void ValidateDeletions(StandSaveCatalog state)
    {
        Bound(state.DeletedImages, MaximumOperations);
        if (state.DeletedImages.Any(x => x is null || x.OperationId == Guid.Empty || x.ContentOperationId == Guid.Empty) ||
            state.DeletedImages.Select(x => x.OperationId).Distinct().Count() != state.DeletedImages.Length)
            throw new InvalidDataException("Invalid standalone deletion identities.");
        Unique(state.DeletedImages.Select(x => x.ImageId));
        var operations = state.Operations.ToDictionary(x => x.OperationId);
        var current = state.Images.Select(x => x.Metadata.ImageId).ToHashSet();
        var documents = state.Documents.Select(x => x.Metadata.DocumentId).ToHashSet();
        foreach (var deletion in state.DeletedImages)
        {
            Property(deletion.BeforeProperties); Property(deletion.AfterProperties);
            Bound(deletion.BeforeImages, MaximumImages); Bound(deletion.AfterImages, MaximumImages);
            foreach (var image in deletion.BeforeImages) Image(image);
            foreach (var image in deletion.AfterImages) Image(image);
            var proof = DeletionReceipt(state, deletion); proof.Validate();
            var imageBefore = deletion.BeforeImages.Single(x => x.ImageId == deletion.ImageId);
            if (current.Contains(deletion.ImageId) || !documents.Contains(deletion.BeforeProperties.DocumentId) ||
                operations.ContainsKey(deletion.OperationId) || !operations.TryGetValue(deletion.ContentOperationId, out var owner) ||
                owner.Phase != StandCatalogSavePhase.Finalized || owner.Identities.DocumentId != imageBefore.DocumentId ||
                owner.Identities.ImageId != deletion.ImageId || owner.Stage.Artifact.Pages != imageBefore.Pages ||
                owner.Stage.Artifact.Bytes != imageBefore.Bytes || imageBefore.ImageId >= state.NextImageId ||
                imageBefore.Format != (owner.Stage.Artifact.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF"))
                throw new InvalidDataException("Deleted image lost its historical content ownership.");
        }
    }

    /// <summary>Сохраняет все прежние подтверждения и разрешает исчезновение текущего изображения только при точном подтверждении в той же публикации.</summary>
    private static void PreserveDeletions(StandSaveCatalog before, StandSaveCatalog after)
    {
        var next = after.DeletedImages.ToDictionary(x => x.OperationId);
        foreach (var old in before.DeletedImages)
            if (!next.TryGetValue(old.OperationId, out var retained) || JsonSerializer.Serialize(old, Json) != JsonSerializer.Serialize(retained, Json))
                throw new InvalidDataException("Standalone deletion history changed.");
        var oldProofs = before.DeletedImages.Select(x => x.OperationId).ToHashSet();
        var currentImages = after.Images.Select(x => x.Metadata.ImageId).ToHashSet();
        foreach (var original in before.Images.Where(x => !currentImages.Contains(x.Metadata.ImageId)))
        {
            var proof = after.DeletedImages.SingleOrDefault(x => x.ImageId == original.Metadata.ImageId);
            var replacements = after.PrintedReplacements.Where(value =>
                !before.PrintedReplacements.Any(old => old.OperationId == value.OperationId) &&
                value.BeforeImages.Any(image => image.ImageId == original.Metadata.ImageId && image.PrintedFormId == value.FormId)).ToArray();
            if (proof is null && replacements.Length == 1) continue;
            if (proof is null || replacements.Length != 0 || oldProofs.Contains(proof.OperationId) || proof.ContentOperationId != original.OperationId)
                throw new InvalidDataException("Current image disappeared without new deletion evidence.");
        }
        foreach (var proof in after.DeletedImages.Where(x => !oldProofs.Contains(x.OperationId)))
        {
            var captured = DeletionReceipt(after, proof);
            var oldDocument = before.Documents.SingleOrDefault(x => x.Metadata.DocumentId == proof.BeforeProperties.DocumentId);
            var newDocument = after.Documents.SingleOrDefault(x => x.Metadata.DocumentId == proof.AfterProperties.DocumentId);
            if (oldDocument is null || newDocument is null ||
                !captured.Before.HasSameRevision(Facts(before, oldDocument)) || !captured.After.HasSameRevision(Facts(after, newDocument)) ||
                !before.Images.Any(x => x.Metadata.ImageId == proof.ImageId && x.OperationId == proof.ContentOperationId))
                throw new InvalidDataException("New deletion proof differs from the whole publication.");
        }
    }

    /// <summary>Сопоставляет только внешнее проверенное закрытое пространство; абстрактные сущности не входят в непрозрачную запись JSON.</summary>
    internal static DocumentImageDeletionReceipt DeletionReceipt(StandSaveCatalog state, StandDeletedImage deletion) =>
        new(deletion.OperationId, new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), deletion.BeforeProperties,
            deletion.BeforeImages, deletion.BeforeMainImageId), deletion.ImageId,
            new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), deletion.AfterProperties, deletion.AfterImages,
                deletion.AfterMainImageId), deletion.DeletedAt);

    /// <summary>Фиксирует полные упорядоченные текущие сведения изображений, свойств и основного указателя без чтения окончательных байтов файлов.</summary>
    internal static DocumentMergeFacts Facts(StandSaveCatalog state, StandSavedDocument document) =>
        new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), document.Metadata,
            state.Images.Where(x => x.Metadata.DocumentId == document.Metadata.DocumentId).Select(x => x.Metadata).ToImmutableArray(), document.MainImageId);
}
