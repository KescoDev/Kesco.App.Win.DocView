using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <summary>Регистрирует фактический защищённый TIFF/PDF поставщика как постоянный закрытый тестовый источник факса.</summary>
    /// <remarks>Trusted stand composition only. Caller retains its source lease through this awaited task.
    /// Catalog intent precedes the one worker copy; independent verification precedes Sealed. Existing
    /// intent is verified only, never recopied. Uncertainty retains catalog/file evidence. Fixture sources
    /// survive save completion and runtime shutdown within existing file/catalog budgets. No SQL, original
    /// deletion, picker fabrication or saved document/image identity. Facts must already be registered.</remarks>
    public Task<AcquiredFaxDocumentSaveSource> RegisterFaxSourceAsync(Guid sourceId, DocumentFaxSaveFacts facts,
        DocumentSaveArtifact artifact, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(facts); facts.Validate();
        ArgumentNullException.ThrowIfNull(artifact); artifact.Validate();
        if (sourceId == Guid.Empty || facts.AssociatedImageId is not null)
            throw new ArgumentException("An explicit unassociated fixture source is required.");
        return OwnedAsync("RegisterFaxSource", sourceId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            RequireOrigin(current.State, facts.Origin);
            var actual = ReadFaxFacts(current.State, facts.Fax);
            if (!Volatile.Read(ref directory).ActorEnabled || facts.ActorId != actorId)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (actual is null || actual != facts || actual.TransferEndedAt is null || actual.TransferEndedAt == DateTime.MinValue)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var prior = current.State.FaxSources.SingleOrDefault(value => value.FaxId == facts.Fax.FaxId);
            bool created = prior is null;
            if (created)
            {
                if (current.State.FaxSources.Length >= StandSaveCatalogRepository.MaximumFaxAcquisitions)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                prior = new(sourceId, facts.Fax.FaxId, artifact, false);
                current = await repository.WriteObservedAsync(current, current.State with
                {
                    Revision = checked(current.State.Revision + 1),
                    FaxSources = current.State.FaxSources.Add(prior)
                }, ct).ConfigureAwait(false);
                // Только это независимо подтверждённое новое намерение владеет первой попыткой копирования.
                await artifacts.RetainAsync(sourceId, artifact, ct).ConfigureAwait(false);
            }
            else if (prior!.SourceId != sourceId || prior.Artifact != artifact)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            await artifacts.VerifyAsync(sourceId, artifact, ct).ConfigureAwait(false);
            current = await CurrentAsync(ct).ConfigureAwait(false);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var observed = current.State.FaxSources.Single(value => value.SourceId == sourceId);
            if (observed.Artifact != artifact || observed.FaxId != facts.Fax.FaxId || ReadFaxFacts(current.State, facts.Fax) != facts)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            if (!observed.Sealed)
                current = await repository.WriteObservedAsync(current, current.State with
                {
                    Revision = checked(current.State.Revision + 1),
                    FaxSources = current.State.FaxSources.SetItem(Index(current.State.FaxSources, value => value.SourceId == sourceId),
                        observed with { Sealed = true })
                }, ct).ConfigureAwait(false);
            return new AcquiredFaxDocumentSaveSource(sourceId, new(Guid.NewGuid(), facts), artifact);
        }, token);
    }

    /// <summary>Фиксирует точный подтверждённый постоянный тестовый источник без открытия пикселей и изменения состояния.</summary>
    public Task<AcquiredFaxDocumentSaveSource?> ReadFaxSourceAsync(DocumentReadContext origin, DocumentSaveFax fax, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(origin); ArgumentNullException.ThrowIfNull(fax);
        if (fax.FaxId <= 0) throw new ArgumentException("An actual fax identity is required.");
        return OwnedAsync("ReadFaxSource", Guid.Empty, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false); RequireOrigin(current.State, origin);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            var facts = ReadFaxFacts(current.State, fax);
            if (facts is null) return null;
            if (facts.AssociatedImageId is not null) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var actual = current.State.FaxSources.SingleOrDefault(value => value.FaxId == fax.FaxId);
            if (actual is null) return null;
            if (!actual.Sealed) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            return new AcquiredFaxDocumentSaveSource(actual.SourceId, new(Guid.NewGuid(), facts), actual.Artifact);
        }, token);
    }

    /// <inheritdoc />
    public Task<IEditingArtifactLease> OpenAsync(AcquiredFaxDocumentSaveSource source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); source.Validate();
        return OwnedAsync("OpenFaxSource", source.SourceId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var actual = RequireFaxSource(current.State, source);
            if (!Volatile.Read(ref directory).ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (ReadFaxFacts(current.State, source.Capture.Facts.Fax)?.AssociatedImageId is not null)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            // Успех передаёт новую аренду напрямую; отмена и проверка после передачи не должны её потерять.
            return await artifacts.OpenCompanionAsync(actual.SourceId, actual.Artifact, ct).ConfigureAwait(false);
        }, token);
    }

    /// <summary>Сопоставляет каждое неизменное поле получения, исходных значений и источника с фактическими закрытыми полномочиями.</summary>
    private StandFaxSource RequireFaxSource(StandSaveCatalog state, AcquiredFaxDocumentSaveSource source)
    {
        source.Validate(); RequireOrigin(state, source.Capture.Facts.Origin);
        var actual = state.FaxSources.SingleOrDefault(value => value.SourceId == source.SourceId);
        var facts = state.FaxAcquisitions.SingleOrDefault(value => value.FaxId == source.Capture.Facts.Fax.FaxId);
        if (actual is not { Sealed: true } || actual.FaxId != source.Capture.Facts.Fax.FaxId ||
            actual.Artifact != source.Artifact || facts is null ||
            StandSaveCatalogRepository.FaxFacts(state, facts, null) != source.Capture.Facts)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        return actual;
    }
}
