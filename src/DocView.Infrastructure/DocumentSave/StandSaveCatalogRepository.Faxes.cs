using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

internal sealed partial class StandSaveCatalogRepository
{
    internal const int MaximumFaxAcquisitions = 128;

    /// <summary>Validates bounded private acquisition defaults independently of saved fax/image associations.</summary>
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
    }

    /// <summary>Prevents overwriting/dropping fixture history or creating an unobserved acquisition during namespace creation.</summary>
    private static void PreserveFaxAcquisitions(StandSaveCatalog before, StandSaveCatalog after)
    {
        var current = after.FaxAcquisitions.ToDictionary(value => value.FaxId);
        foreach (var value in before.FaxAcquisitions)
            if (!current.TryGetValue(value.FaxId, out var preserved) || preserved != value)
                throw new InvalidDataException("Registered fax facts changed or disappeared.");
    }

    /// <summary>Maps private defaults to the enclosing actual namespace; association remains a separate current observation.</summary>
    internal static DocumentFaxSaveFacts FaxFacts(StandSaveCatalog state, StandFaxAcquisition value, int? associatedImageId) =>
        new(new SimulatorDocumentContext(state.CatalogId, state.ActorId), state.ActorId,
            new(value.FaxId, value.Incoming), value.FolderId, value.TransferEndedAt, associatedImageId,
            value.SenderAddress, value.SenderPersonId, value.SenderName, value.RecipientPersonId, value.RecipientName);
}
