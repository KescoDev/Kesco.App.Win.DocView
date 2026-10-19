using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class StandDocumentSaveBoundary
{
    /// <inheritdoc />
    public Task<DocumentSaveCompletionReview> ReadCompletionAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(entry); DocumentSaveJournalRules.Validate(entry);
        return OwnedAsync("ReviewCompletion", entry.OperationId, async ct =>
        {
            var current = await CurrentAsync(ct).ConfigureAwait(false);
            var operation = RequireOperation(current.State, entry.OperationId);
            var content = CurrentContent(current.State, operation);
            if (!DocumentSaveJournalRules.ConfirmsContent(entry, content) || entry.Mode != operation.Intent.Mode ||
                entry.Required != operation.Required || operation.Stage.Token != entry.StageToken || operation.Stage.Artifact != entry.Artifact)
                throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
            _ = await files.InspectAsync(operation.OperationId, operation.Stage, ct).ConfigureAwait(false);
            var refreshed = await CurrentAsync(ct).ConfigureAwait(false);
            if (refreshed.State.Revision != current.State.Revision)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            return CompletionReview(refreshed.State, operation);
        }, token);
    }

    /// <inheritdoc />
    public Task<DocumentSaveRequiredSteps> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(approval); approval.Validate();
        return OwnedAsync("ContinueCompletion", approval.Review.OperationId, async ct =>
        {
            var completed = DocumentSaveRequiredSteps.None;
            try
            {
                var current = await CurrentAsync(ct).ConfigureAwait(false);
                var operation = RequireOperation(current.State, approval.Review.OperationId);
                completed = operation.Completed;
                if (current.State.CompletionAttempts.Any(value => value.AttemptId == approval.AttemptId))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
                if (!SameCompletionReview(CompletionReview(current.State, operation), approval.Review))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                _ = await files.InspectAsync(operation.OperationId, operation.Stage, ct).ConfigureAwait(false);
                current = await CurrentAsync(ct).ConfigureAwait(false);
                operation = RequireOperation(current.State, operation.OperationId);
                if (!SameCompletionReview(CompletionReview(current.State, operation), approval.Review))
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
                if (current.State.CompletionAttempts.Length >= StandSaveCatalogRepository.MaximumOperations ||
                    current.State.CompletionAttempts.Count(value => value.OperationId == operation.OperationId) >= 8)
                    throw new DocumentSaveOperationException(DocumentSaveIssue.Busy);
                var capture = new StandCompletionAttempt(approval.AttemptId, operation.OperationId, current.State.Revision,
                    operation.Completed, approval.Review.Content.Properties, approval.Review.Content.Image,
                    approval.Review.Content.MainImageId, approval.Review.Links, approval.Confirmations);
                current = await repository.WriteObservedAsync(current, current.State with
                {
                    Revision = checked(current.State.Revision + 1),
                    CompletionAttempts = current.State.CompletionAttempts.Add(capture),
                    Operations = current.State.Operations.SetItem(Index(current.State.Operations, value => value.OperationId == operation.OperationId),
                        operation with { FinalizationStarted = true })
                }, ct).ConfigureAwait(false);
                ct.ThrowIfCancellationRequested();
                await FaultAsync(StandSaveFaultPoint.CompletionAttemptRecorded, operation.OperationId, ct).ConfigureAwait(false);
                operation = RequireOperation(current.State, operation.OperationId);
                if ((operation.Completed & DocumentSaveRequiredSteps.PropertiesAndPersons) == 0)
                {
                    current = await CompletePersonsAsync(current, operation, operation.Intent.Properties, approval.Confirmations, ct).ConfigureAwait(false);
                    operation = RequireOperation(current.State, operation.OperationId); completed = operation.Completed;
                    await FaultAsync(StandSaveFaultPoint.PersonsPublished, operation.OperationId, ct).ConfigureAwait(false);
                }
                if ((operation.Required & ~operation.Completed & DocumentSaveRequiredSteps.Links) != 0)
                {
                    var links = approval.Review.Links.Select(value => new StandCatalogLinkIntent(value.Target.DocumentId,
                        value.Target, value.Direction, value.FieldId)).ToImmutableArray();
                    current = await CompleteLinksAsync(current, operation, ct, links).ConfigureAwait(false);
                    operation = RequireOperation(current.State, operation.OperationId); completed = operation.Completed;
                    await FaultAsync(StandSaveFaultPoint.LinksPublished, operation.OperationId, ct).ConfigureAwait(false);
                }
                if ((operation.Required & ~operation.Completed & DocumentSaveRequiredSteps.FaxAssociation) != 0)
                {
                    current = await CompleteFaxAsync(current, operation, operation.FaxSourceId!.Value, operation.Fax!, ct).ConfigureAwait(false);
                    operation = RequireOperation(current.State, operation.OperationId); completed = operation.Completed;
                    await FaultAsync(StandSaveFaultPoint.FaxPublished, operation.OperationId, ct).ConfigureAwait(false);
                }
                if (completed != operation.Required) throw new DocumentSaveOperationException(DocumentSaveIssue.FinalizationIncomplete);
                _ = await PublishOperationAsync(current, operation with { Phase = StandCatalogSavePhase.Finalized }, ct).ConfigureAwait(false);
                return completed;
            }
            catch (Exception error)
            {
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

    /// <summary>Сопоставляет текущие закрытые полномочия и исходные требуемые идентификаторы со свежими исходными состояниями видимых связей.</summary>
    private DocumentSaveCompletionReview CompletionReview(StandSaveCatalog state, StandCatalogOperation operation)
    {
        var content = CurrentContent(state, operation);
        RequireCompletionAuthority(operation, content);
        var links = operation.Links.Select(value => new DocumentSaveCompletionLink(RequireDocument(state, value.TargetId),
            value.Direction, value.FieldId, state.Links.Contains(CompletionPair(operation, value)))).ToImmutableArray();
        var review = new DocumentSaveCompletionReview(operation.OperationId, new SimulatorDocumentContext(state.CatalogId, actorId),
            state.Revision, content, operation.Required, operation.Intent.Mode, operation.Stage.Token, operation.Intent.Properties, links, operation.Fax)
        {
            RequiredConfirmations = (operation.Completed & DocumentSaveRequiredSteps.PropertiesAndPersons) == 0 &&
                operation.Intent.Mode != DocumentSaveMode.ReplaceImage && !operation.Intent.Properties.EditablePersonIds.IsEmpty &&
                Volatile.Read(ref directory).Types.Any(value => value.TypeId == content.Properties.Values.TypeId && value.CountryConfirmationRequired)
                    ? [DocumentPropertyIssue.CountryMismatch] : []
        };
        review.Validate(); return review;
    }

    /// <summary>Проверяет текущие права стенда до записи явной попытки; последующие перепроверки групп обязательны.</summary>
    private void RequireCompletionAuthority(StandCatalogOperation operation, DocumentSaveProbe content)
    {
        var facts = Volatile.Read(ref directory);
        var type = facts.Types.SingleOrDefault(value => value.TypeId == content.Properties.Values.TypeId);
        if (!facts.ActorEnabled || type is null || content.Properties.AllowedFields != DocumentPropertyFields.All)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        if ((operation.Completed & DocumentSaveRequiredSteps.PropertiesAndPersons) == 0 &&
            operation.Intent.Mode != DocumentSaveMode.ReplaceImage && !operation.Intent.Properties.EditablePersonIds.IsEmpty)
        {
            bool permitted = operation.Intent.Mode == DocumentSaveMode.NewDocument
                ? operation.Intent.Properties.EditablePersonIds.Any(facts.VisiblePersonIds.Contains)
                : operation.Intent.Properties.EditablePersonIds.All(facts.VisiblePersonIds.Contains);
            if (!permitted) throw new DocumentSaveOperationException(DocumentSaveIssue.Denied);
        }
    }

    /// <summary>Включает полные текущие версии и точные упорядоченные идентификаторы; ссылочное равенство массивов не даёт полномочий.</summary>
    private static bool SameCompletionReview(DocumentSaveCompletionReview actual, DocumentSaveCompletionReview captured) =>
        actual.OperationId == captured.OperationId && actual.Origin == captured.Origin && actual.Revision == captured.Revision &&
        actual.Required == captured.Required && actual.Mode == captured.Mode && actual.StageToken == captured.StageToken &&
        actual.Fax == captured.Fax && actual.Content.Identities == captured.Content.Identities &&
        actual.Content.Artifact == captured.Content.Artifact && actual.Content.ArchiveId == captured.Content.ArchiveId &&
        actual.Content.Backend == captured.Content.Backend && actual.Content.Completed == captured.Content.Completed &&
        actual.Content.Image == captured.Content.Image && actual.Content.MainImageId == captured.Content.MainImageId &&
        actual.Content.Properties.HasSameRevision(captured.Content.Properties) &&
        SameDraft(actual.OriginalProperties, captured.OriginalProperties) &&
        actual.RequiredConfirmations.SequenceEqual(captured.RequiredConfirmations) && actual.Links.Length == captured.Links.Length &&
        actual.Links.Zip(captured.Links).All(pair => pair.First.Direction == pair.Second.Direction && pair.First.FieldId == pair.Second.FieldId &&
            pair.First.AlreadyPresent == pair.Second.AlreadyPresent && pair.First.Target.HasSameRevision(pair.Second.Target));

    /// <summary>Точная исходная прямая связь стенда; правила полей и общих связей не преобразуются в другую операцию.</summary>
    internal static StandCatalogLink CompletionPair(StandCatalogOperation operation, StandCatalogLinkIntent link) =>
        link.Direction == CatalogLinkDirection.Bases ? new(link.TargetId, operation.Identities.DocumentId, link.FieldId) :
            new(operation.Identities.DocumentId, link.TargetId, link.FieldId);
}
