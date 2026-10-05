using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Publishes only this registered acquisition's exact current image association and required-group proof.</summary>
    /// <remarks>Called after persons/links by the owned finalization operation. Independent source seal
    /// and refreshed full-content checks precede one private CAS. The resulting group remains observable
    /// on later faults; recovery never reruns it. This simulates the separate original two-ID fax step,
    /// without claiming the native SQL INSERT is atomic with file/metadata/other groups.</remarks>
    private async Task<StandCatalogRevision> CompleteFaxAsync(StandCatalogRevision current,
        StandCatalogOperation operation, DocumentSaveRequest request, CancellationToken token)
    {
        if (request.Source is not AcquiredFaxDocumentSaveSource captured || request.Fax is not { } fax ||
            operation.FaxSourceId != captured.SourceId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var source = RequireFaxSource(current.State, captured);
        var expected = CurrentContent(current.State, operation);
        await artifacts.VerifyAsync(source.SourceId, source.Artifact, token).ConfigureAwait(false);
        current = await CurrentAsync(token).ConfigureAwait(false);
        operation = RequireOperation(current.State, operation.OperationId);
        _ = RequireFaxSource(current.State, captured);
        var actual = CurrentContent(current.State, operation);
        if (actual.Image != expected.Image || actual.MainImageId != expected.MainImageId ||
            !actual.Properties.HasSameRevision(expected.Properties) || operation.Fax != fax ||
            operation.FaxSourceId != source.SourceId || !operation.FinalizationStarted ||
            (operation.Completed & DocumentSaveRequiredSteps.FaxAssociation) != 0 ||
            current.State.Faxes.Any(value => value.FaxId == fax.FaxId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        if (current.State.Faxes.Length >= StandSaveCatalogRepository.MaximumLinks)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
        var association = new StandCatalogFax(fax.FaxId, fax.Incoming, operation.Identities.ImageId);
        var changed = operation with
        {
            Completed = operation.Completed | DocumentSaveRequiredSteps.FaxAssociation,
            Proof = operation.Proof with { Fax = association }
        };
        return await repository.WriteObservedAsync(current, current.State with
        {
            Revision = checked(current.State.Revision + 1),
            Faxes = current.State.Faxes.Add(association),
            Operations = current.State.Operations.SetItem(Index(current.State.Operations, value => value.OperationId == operation.OperationId), changed)
        }, token).ConfigureAwait(false);
    }
}
