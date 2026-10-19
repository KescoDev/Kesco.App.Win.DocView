using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Явно регистрирует неизменные искусственные исходные значения получения в этом закрытом пространстве стенда.</summary>
    /// <remarks>Trusted test-stand composition only; never expose as a normal user action. Actual current
    /// namespace/actor and configured person identities are required. No SQL, source file selection, image
    /// identity or association is granted. Same-ID identical registration only observes existing evidence;
    /// a changed capture conflicts. One finite owner operation/CAS; unknown publication is never replayed.</remarks>
    public Task<DocumentFaxSaveFacts> RegisterFaxAcquisitionAsync(DocumentFaxSaveFacts facts, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(facts); facts.Validate();
        if (facts.Origin is not SimulatorDocumentContext || facts.AssociatedImageId is not null ||
            facts.TransferEndedAt is null || facts.TransferEndedAt == DateTime.MinValue)
            throw new ArgumentException("Unassociated explicit stand acquisition facts are required.");
        return OwnedAsync("RegisterFaxFacts", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            RequireOrigin(current.State, facts.Origin);
            var directoryFacts = Volatile.Read(ref directory);
            if (facts.ActorId != actorId || !directoryFacts.ActorEnabled ||
                facts.SenderPersonId != 0 && !directoryFacts.VisiblePersonIds.Contains(facts.SenderPersonId) ||
                facts.RecipientPersonId != 0 && !directoryFacts.VisiblePersonIds.Contains(facts.RecipientPersonId))
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var capture = new StandFaxAcquisition(facts.Fax.FaxId, facts.Fax.Incoming, facts.FolderId,
                facts.TransferEndedAt.Value, facts.SenderAddress, facts.SenderPersonId, facts.SenderName,
                facts.RecipientPersonId, facts.RecipientName);
            var prior = current.State.FaxAcquisitions.SingleOrDefault(value => value.FaxId == capture.FaxId);
            if (prior is not null)
            {
                if (prior != capture) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                return ReadFaxFacts(current.State, facts.Fax)!;
            }
            if (current.State.FaxAcquisitions.Length >= StandSaveCatalogRepository.MaximumFaxAcquisitions)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            var next = current.State with
            {
                Revision = checked(current.State.Revision + 1),
                FaxAcquisitions = current.State.FaxAcquisitions.Add(capture)
            };
            var observed = await repository.WriteObservedAsync(current, next, ct).ConfigureAwait(false);
            return ReadFaxFacts(observed.State, facts.Fax)!;
        }, token);
    }

    /// <inheritdoc />
    public Task<DocumentFaxSaveFacts?> ReadAsync(DocumentReadContext origin, int actorId,
        DocumentSaveFax fax, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(fax);
        if (actorId <= 0 || fax.FaxId <= 0) throw new ArgumentException("Actual fax and actor identities are required.");
        return OwnedAsync("ReadFaxFacts", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            RequireOrigin(current.State, origin);
            if (actorId != this.actorId || !Volatile.Read(ref directory).ActorEnabled) return null;
            return ReadFaxFacts(current.State, fax);
        }, token);
    }

    /// <summary>Наблюдает точные зарегистрированное направление и текущую связь в едином проверенном снимке каталога.</summary>
    private static DocumentFaxSaveFacts? ReadFaxFacts(StandSaveCatalog state, DocumentSaveFax fax)
    {
        var value = state.FaxAcquisitions.SingleOrDefault(row => row.FaxId == fax.FaxId);
        if (value is null || value.Incoming != fax.Incoming) return null;
        int? associated = state.Faxes.Where(row => row.FaxId == fax.FaxId).Select(row => (int?)row.ImageId).FirstOrDefault();
        return StandSaveCatalogRepository.FaxFacts(state, value, associated);
    }
}
