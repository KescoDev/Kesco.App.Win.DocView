using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate(); ArgumentNullException.ThrowIfNull(content);
        return OwnedAsync("Finalize", request.OperationId, async ct =>
        {
            var completed = content.Completed;
            try
            {
                if (content.Backend != DocumentSaveBackend.SimulatorArchive || !content.ContentConfirmed || request.ActorId != actorId ||
                    content.ArchiveId != archiveId || content.Identities is null || (completed & ~request.Required) != 0)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                var current = await CurrentAsync(ct).ConfigureAwait(false);
                var operation = RequireOperation(current.State, request.OperationId);
                var actual = CurrentContent(current.State, operation);
                if (actual.Identities != content.Identities || actual.Image != content.Image || !actual.Properties.HasSameRevision(content.Properties) ||
                    operation.Completed != completed || !SameIntent(operation.Intent, request.Intent) ||
                    operation.Required != request.Required || operation.Fax != request.Fax || operation.Links.Length != request.Links.Length ||
                    operation.FaxSourceId != request.Source.CapturedAcquisition()?.SourceId)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                foreach (var link in request.Links)
                {
                    RequireOrigin(current.State, link.Target.Origin);
                    if (!operation.Links.Any(x => x.TargetId == link.Target.DocumentId && x.Direction == link.Direction && x.FieldId == link.FieldId &&
                        x.Baseline.HasSameRevision(link.Baseline))) throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
                }
                if (operation.Phase == StandCatalogSavePhase.Finalized) return operation.Completed;
                if (operation.FinalizationStarted) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                operation = operation with { FinalizationStarted = true };
                current = await PublishOperationAsync(current, operation, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                current = await CompletePersonsAsync(current, operation, request.Intent.Properties, request.Confirmations, ct).ConfigureAwait(false);
                operation = RequireOperation(current.State, request.OperationId); completed = operation.Completed;
                await FaultAsync(StandSaveFaultPoint.PersonsPublished, request.OperationId, ct).ConfigureAwait(false);
                if ((request.Required & DocumentSaveRequiredSteps.Links) != 0)
                {
                    current = await CompleteLinksAsync(current, operation, ct).ConfigureAwait(false);
                    operation = RequireOperation(current.State, request.OperationId); completed = operation.Completed;
                    await FaultAsync(StandSaveFaultPoint.LinksPublished, request.OperationId, ct).ConfigureAwait(false);
                }
                if (request.Fax is not null)
                {
                    current = await CompleteFaxAsync(current, operation, request, ct).ConfigureAwait(false);
                    operation = RequireOperation(current.State, request.OperationId); completed = operation.Completed;
                    await FaultAsync(StandSaveFaultPoint.FaxPublished, request.OperationId, ct).ConfigureAwait(false);
                }
                if (completed != request.Required) throw new DocumentSaveOperationException(DocumentSaveIssue.FinalizationIncomplete);
                _ = await PublishOperationAsync(current, operation with { Phase = StandCatalogSavePhase.Finalized }, ct).ConfigureAwait(false);
                return completed;
            }
            catch (Exception error)
            {
                // Сохраняем фактическую независимо наблюдаемую устойчивую начальную часть при поздней отмене или ошибке. Недостающие группы
                // не предполагаются и не повторяются; восстановление только проверяет эту точную частную операцию.
                throw new DocumentSaveFinalizationException(completed, error switch
                {
                    DocumentSaveOperationException issue => issue.Issue,
                    OperationCanceledException => DocumentSaveIssue.Cancelled,
                    TimeoutException => DocumentSaveIssue.TimedOut,
                    _ => DocumentSaveIssue.DependencyFailed
                });
            }
        }, token);
    }

    /// <summary>Публикует выбранных редактируемых лиц с сохранением производных и подписанных строк и монотонных фактических идентификаторов строк.</summary>
    private async Task<StandCatalogRevision> CompletePersonsAsync(StandCatalogRevision current, StandCatalogOperation operation,
        DocumentPropertyDraft draft, ImmutableArray<DocumentPropertyIssue> confirmations, CancellationToken token)
    {
        var expected = CurrentContent(current.State, operation);
        current = await CurrentAsync(token).ConfigureAwait(false);
        var state = current.State; var actual = CurrentContent(state, operation);
        if (actual.Image != expected.Image || actual.MainImageId != expected.MainImageId || !actual.Properties.HasSameRevision(expected.Properties))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var facts = Volatile.Read(ref directory);
        if (operation.Intent.Mode == DocumentSaveMode.ReplaceImage || draft.EditablePersonIds.IsEmpty)
        {
            if (!facts.ActorEnabled) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
            if (operation.Intent.Mode == DocumentSaveMode.ReplaceImage && (draft.Values != actual.Properties.Values ||
                !draft.EditablePersonIds.SequenceEqual(actual.Properties.Persons.Where(person => person.Position == 0).Select(person => person.PersonId))))
                throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
            // Исходная сокращённая замена файла и пустое выделение полной вставки не вызывают SetDocPersons.
            // Сохраняем только сведения наблюдения; изменения имитируемого аудита ролей и документов здесь не выполняются.
            return await PublishOperationAsync(current, operation with
            {
                Completed = operation.Completed | DocumentSaveRequiredSteps.PropertiesAndPersons,
                Proof = operation.Proof with { Properties = actual.Properties }
            }, token).ConfigureAwait(false);
        }
        var type = facts.Types.SingleOrDefault(x => x.TypeId == actual.Properties.Values.TypeId);
        bool personsAuthorized = operation.Intent.Mode == DocumentSaveMode.NewDocument
            ? draft.EditablePersonIds.Any(facts.VisiblePersonIds.Contains)
            : draft.EditablePersonIds.All(facts.VisiblePersonIds.Contains);
        if (!facts.ActorEnabled || type is null || !personsAuthorized) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if (type.CountryConfirmationRequired && !confirmations.Contains(DocumentPropertyIssue.CountryMismatch))
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReviewRequired);
        var selected = draft.EditablePersonIds;
        var previous = actual.Properties.Persons;
        var persons = previous.Where(x => x.Position != 0 || x.SignatureProtected || selected.Contains(x.PersonId)).ToImmutableArray().ToBuilder();
        int next = state.NextPersonRoleId; DateTime now = NextTimestamp(state);
        foreach (int person in selected)
        {
            if (persons.Any(x => x.PersonId == person)) continue;
            if (next == int.MaxValue) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
            persons.Add(new(next++, person, 0, actorId, now, false));
        }
        var properties = actual.Properties with { Persons = persons.OrderBy(x => x.Id).ToImmutableArray(), ModifiedAt = now, ModifiedBy = actorId };
        var document = state.Documents.Single(x => x.Metadata.DocumentId == properties.DocumentId) with { Metadata = properties };
        var changed = operation with { Completed = operation.Completed | DocumentSaveRequiredSteps.PropertiesAndPersons, Proof = operation.Proof with { Properties = properties } };
        var nextState = state with
        {
            Revision = checked(state.Revision + 1),
            NextPersonRoleId = next,
            Documents = state.Documents.SetItem(Index(state.Documents, x => x.Metadata.DocumentId == properties.DocumentId), document),
            Operations = state.Operations.SetItem(Index(state.Operations, x => x.OperationId == operation.OperationId), changed)
        };
        return await repository.WriteObservedAsync(current, nextState, token).ConfigureAwait(false);
    }

    /// <summary>Перепроверяет каждую зафиксированную цель и публикует только явные прямые связи: основания перед результатами.</summary>
    private async Task<StandCatalogRevision> CompleteLinksAsync(StandCatalogRevision current, StandCatalogOperation operation, CancellationToken token,
        ImmutableArray<StandCatalogLinkIntent>? approvedLinks = null)
    {
        var expected = ImmutableArray.CreateBuilder<StandCatalogLink>();
        foreach (var link in (approvedLinks ?? operation.Links).OrderBy(x => x.Direction == CatalogLinkDirection.Bases ? 0 : 1))
        {
            current = await CurrentAsync(token).ConfigureAwait(false);
            _ = CurrentContent(current.State, RequireOperation(current.State, operation.OperationId));
            var target = RequireDocument(current.State, link.TargetId);
            if (!target.HasSameRevision(link.Baseline)) throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            var pair = link.Direction == CatalogLinkDirection.Bases ? new StandCatalogLink(link.TargetId, operation.Identities.DocumentId, link.FieldId) :
                new StandCatalogLink(operation.Identities.DocumentId, link.TargetId, link.FieldId);
            expected.Add(pair);
            if (!current.State.Links.Contains(pair))
            {
                if (current.State.Links.Length >= StandSaveCatalogRepository.MaximumLinks) throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                current = await repository.WriteObservedAsync(current, current.State with
                { Revision = checked(current.State.Revision + 1), Links = current.State.Links.Add(pair) }, token).ConfigureAwait(false);
            }
        }
        operation = RequireOperation(current.State, operation.OperationId);
        return await PublishOperationAsync(current, operation with
        { Completed = operation.Completed | DocumentSaveRequiredSteps.Links, Proof = operation.Proof with { Links = expected.ToImmutable() } }, token).ConfigureAwait(false);
    }

    /// <summary>Публикует одну монотонную закрытую версию операции относительно точного наблюдаемого хеша каталога.</summary>
    private Task<StandCatalogRevision> PublishOperationAsync(StandCatalogRevision current, StandCatalogOperation operation, CancellationToken token) =>
        repository.WriteObservedAsync(current, current.State with
        { Revision = checked(current.State.Revision + 1), Operations = current.State.Operations.SetItem(Index(current.State.Operations, x => x.OperationId == operation.OperationId), operation) }, token);
}
