using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); DocumentSaveJournalRules.Validate(entry);
        return OwnedAsync<DocumentSaveProbe?>("Probe", entry.OperationId, async ct =>
        {
            if (entry.Backend != DocumentSaveBackend.SimulatorArchive || entry.ActorId != actorId || entry.ArchiveId != archiveId ||
                entry.Identities is null || entry.Artifact is null || entry.StageToken is null)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var before = await CurrentAsync(ct).ConfigureAwait(false);
            var operation = RequireOperation(before.State, entry.OperationId);
            if (operation.Identities != entry.Identities || operation.Stage != new DocumentSaveStage(entry.StageToken.Value, entry.ArchiveId, entry.Artifact) ||
                operation.Intent.Mode != entry.Mode || operation.Required != entry.Required || operation.Intent.DocumentId != entry.TargetDocumentId ||
                operation.Intent.ImageId != entry.TargetImageId) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            if (operation.Phase == StandCatalogSavePhase.Reserved) return null;
            var actual = CurrentContent(before.State, operation);
            _ = await files.InspectAsync(operation.OperationId, operation.Stage, ct).ConfigureAwait(false);
            var after = await CurrentAsync(ct).ConfigureAwait(false);
            var observed = RequireOperation(after.State, entry.OperationId);
            var confirmed = CurrentContent(after.State, observed);
            if (observed.Identities != operation.Identities || observed.Stage != operation.Stage ||
                actual.Image != confirmed.Image || actual.MainImageId != confirmed.MainImageId || !actual.Properties.HasSameRevision(confirmed.Properties))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return confirmed;
        }, token);
    }

    /// <summary>Проверяет текущие закрытые указатели и права и каждое сохранённое подтверждение группы до выдачи квитанции содержимого.</summary>
    private DocumentSaveProbe CurrentContent(StandSaveCatalog state, StandCatalogOperation operation, bool requireCompletionProof = true)
    {
        if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        var ids = operation.Identities;
        var document = state.Documents.SingleOrDefault(x => x.Metadata.DocumentId == ids.DocumentId);
        var image = state.Images.SingleOrDefault(x => x.Metadata.ImageId == ids.ImageId);
        if (operation.Phase == StandCatalogSavePhase.Reserved || document is null || image is null || image.OperationId != operation.OperationId ||
            image.Metadata.DocumentId != ids.DocumentId) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        _ = RequireDocument(state, ids.DocumentId);
        if (requireCompletionProof && (operation.Proof.Properties is { } properties && !document.Metadata.HasSameRevision(properties) ||
            operation.Proof.Links.Any(x => !state.Links.Contains(x)) || operation.Proof.Fax is { } fax && !state.Faxes.Contains(fax)))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return new(ids, archiveId, operation.Stage.Artifact, true, operation.Completed, DocumentSaveBackend.SimulatorArchive,
            image.Metadata, document.MainImageId, document.Metadata);
    }
}
