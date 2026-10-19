using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Публикует только точную текущую связь изображения и подтверждение обязательной группы данного зарегистрированного получения.</summary>
    /// <remarks>Called after persons/links by the owned finalization operation. Independent source seal
    /// and refreshed full-content checks precede one private CAS. The resulting group remains observable
    /// on later faults; recovery never reruns it. This simulates the separate original two-ID fax step,
    /// without claiming the native SQL INSERT is atomic with file/metadata/other groups.</remarks>
    private Task<StandCatalogRevision> CompleteFaxAsync(StandCatalogRevision current,
        StandCatalogOperation operation, DocumentSaveRequest request, CancellationToken token)
    {
        if (request.Source.CapturedAcquisition() is not { } captured || request.Fax is not { } fax ||
            operation.FaxSourceId != captured.SourceId)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        _ = RequireFaxSource(current.State, captured);
        return CompleteFaxAsync(current, operation, captured.SourceId, fax, token);
    }

    /// <summary>Завершает исходную зарегистрированную идентичность получения без построения исполняемого запроса сохранения.</summary>
    private async Task<StandCatalogRevision> CompleteFaxAsync(StandCatalogRevision current,
        StandCatalogOperation operation, Guid sourceId, DocumentSaveFax fax, CancellationToken token)
    {
        var source = RequireCompletionFaxSource(current.State, operation, sourceId, fax);
        var expected = CurrentContent(current.State, operation);
        await artifacts.VerifyAsync(source.SourceId, source.Artifact, token).ConfigureAwait(false);
        current = await CurrentAsync(token).ConfigureAwait(false);
        operation = RequireOperation(current.State, operation.OperationId);
        _ = RequireCompletionFaxSource(current.State, operation, sourceId, fax);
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

    /// <summary>Требует исходный неизменный защищённый источник операции на стенде и совпадающее направление получения.</summary>
    private static StandFaxSource RequireCompletionFaxSource(StandSaveCatalog state, StandCatalogOperation operation,
        Guid sourceId, DocumentSaveFax fax)
    {
        var source = state.FaxSources.SingleOrDefault(value => value.SourceId == sourceId);
        if (source is not { Sealed: true } || source.FaxId != fax.FaxId || operation.Fax != fax || operation.FaxSourceId != sourceId ||
            !state.FaxAcquisitions.Any(value => value.FaxId == fax.FaxId && value.Incoming == fax.Incoming))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return source;
    }
}
