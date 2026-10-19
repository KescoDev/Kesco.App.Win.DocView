using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    internal const int MaximumFaxAcquisitions = 128;

    /// <summary>Проверяет ограниченные закрытые исходные значения получения независимо от сохранённых связей факса и изображения.</summary>
    private static void ValidateFaxAcquisitions(StandSaveCatalog state)
    {
        Bound(state.FaxAcquisitions, MaximumFaxAcquisitions);
        Unique(state.FaxAcquisitions.Select(value => value.FaxId));
        foreach (var value in state.FaxAcquisitions)
        {
            if (value.TransferEndedAt == DateTime.MinValue)
                throw new InvalidDataException("Missing registered fax transfer time.");
            FaxFacts(state, value, null).Validate();
        }
        Bound(state.FaxSources, MaximumFaxAcquisitions);
        Unique(state.FaxSources.Select(value => value.FaxId));
        var sources = state.FaxSources.ToDictionary(value => value.SourceId);
        var otherIds = state.Operations.Select(value => value.OperationId)
            .Concat(state.Remainders.Select(value => value.RetentionOperationId))
            .Concat(state.Remainders.Select(value => value.First.OperationId))
            .Concat(state.Remainders.Where(value => value.Second is not null).Select(value => value.Second!.OperationId))
            .Concat(state.DeletedImages.Select(value => value.OperationId)).ToHashSet();
        foreach (var source in state.FaxSources)
        {
            source.Artifact.Validate();
            if (source.SourceId == Guid.Empty || otherIds.Contains(source.SourceId) ||
                !state.FaxAcquisitions.Any(value => value.FaxId == source.FaxId))
                throw new InvalidDataException("Invalid registered fax source binding.");
        }
        foreach (var operation in state.Operations)
        {
            if (operation.Fax is null)
            {
                if (operation.FaxSourceId is not null) throw new InvalidDataException("Non-fax operation has an acquisition source.");
                continue;
            }
            if (operation.FaxSourceId is not { } sourceId || !sources.TryGetValue(sourceId, out var source) || !source.Sealed ||
                source.FaxId != operation.Fax.FaxId || operation.Source is not null ||
                operation.Intent.Mode is DocumentSaveMode.CopyImage or DocumentSaveMode.ReplaceImage ||
                !state.FaxAcquisitions.Any(value => value.FaxId == source.FaxId && value.Incoming == operation.Fax.Incoming))
                throw new InvalidDataException("Operation lacks actual registered fax source evidence.");
        }
        if (state.Faxes.Any(value => !state.Operations.Any(operation => operation.Proof.Fax == value)))
            throw new InvalidDataException("Fax association lacks actual operation proof.");
    }

    /// <summary>Не допускает перезапись и потерю тестовой истории и создание ненаблюдаемого получения при создании пространства.</summary>
    private static void PreserveFaxAcquisitions(StandSaveCatalog before, StandSaveCatalog after)
    {
        var current = after.FaxAcquisitions.ToDictionary(value => value.FaxId);
        foreach (var value in before.FaxAcquisitions)
            if (!current.TryGetValue(value.FaxId, out var preserved) || preserved != value)
                throw new InvalidDataException("Registered fax facts changed or disappeared.");
        var sources = after.FaxSources.ToDictionary(value => value.SourceId);
        foreach (var value in before.FaxSources)
            if (!sources.TryGetValue(value.SourceId, out var preserved) || value.Sealed && !preserved.Sealed ||
                value with { Sealed = false } != preserved with { Sealed = false })
                throw new InvalidDataException("Registered fax source evidence changed or disappeared.");
    }

    /// <summary>Сопоставляет закрытые исходные значения фактическому внешнему пространству; связь остаётся отдельным текущим наблюдением.</summary>
    internal static DocumentFaxSaveFacts FaxFacts(StandSaveCatalog state, StandFaxAcquisition value, int? associatedImageId) =>
        new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), state.ActorId,
            new(value.FaxId, value.Incoming), value.FolderId, value.TransferEndedAt, associatedImageId,
            value.SenderAddress, value.SenderPersonId, value.SenderName, value.RecipientPersonId, value.RecipientName);
}
