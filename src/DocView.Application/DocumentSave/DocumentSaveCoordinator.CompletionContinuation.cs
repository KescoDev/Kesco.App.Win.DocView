using DocView.Domain;

namespace DocView.Application;

public sealed partial class DocumentSaveCoordinator
{
    /// <summary>Читает неисполняемую проверку завершения в пределах срока; одновременные изменения аннулируют последующее одобрение.</summary>
    /// <remarks>Caller owns the task and view cancellation. No Dispatcher is required. Adapter serializes its
    /// reads with actual mutations; the approval's full private revision catches intervening operations.</remarks>
    public async Task<DocumentSaveCompletionReview> ReadCompletionAsync(Guid operationId, CancellationToken token)
    {
        if (operationId == Guid.Empty) throw new ArgumentException("An exact operation identity is required.");
        lock (admissionSync)
            if (closing) throw new DocumentSaveOperationException(DocumentSaveIssue.Cancelled);
        if (finalization is not IDocumentSaveCompletionContinuation continuation)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromMinutes(2));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, deadline.Token);
        var entry = await journal.ReadAsync(operationId, linked.Token).ConfigureAwait(false);
        if (entry is null) throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        DocumentSaveJournalRules.Validate(entry);
        if (!DocumentSaveJournalRules.MayHaveDispatched(entry) || entry.Identities is null)
            throw new DocumentSaveOperationException(DocumentSaveIssue.ReconciliationRequired);
        var review = await continuation.ReadCompletionAsync(entry, linked.Token).ConfigureAwait(false);
        review.Validate(); RequireJournalCompletionReview(entry, review);
        return review;
    }

    /// <summary>Использует существующую управляемую очередь для явных действий, затем независимо заносит в журнал фактический результат чтения.</summary>
    private async Task<DocumentSaveResult> ContinueCompletionCoreAsync(DocumentSaveCompletionApproval approval, CancellationToken token)
    {
        var entry = await journal.ReadAsync(approval.Review.OperationId, token).ConfigureAwait(false);
        if (entry is null) return MissingJournal(approval.Review.OperationId);
        DocumentSaveJournalRules.Validate(entry);
        if (finalization is not IDocumentSaveCompletionContinuation continuation)
            return FromEntry(entry, DocumentSaveIssue.CapabilityUnavailable);
        var issue = DocumentSaveIssue.None;
        DocumentSaveRequiredSteps? observedCompleted = null;
        try
        {
            RequireJournalCompletionReview(entry, approval.Review);
            observedCompleted = await continuation.ContinueCompletionAsync(approval, token).ConfigureAwait(false);
        }
        catch (DocumentSaveFinalizationException partial) { issue = partial.Issue; observedCompleted = partial.Completed; }
        catch (DocumentSaveOperationException failure) { issue = failure.Issue; }
        catch (OperationCanceledException) { issue = DocumentSaveIssue.Cancelled; }
        catch (Exception error) { DiagnosticFailure(entry.OperationId, entry.Phase, error); issue = DocumentSaveIssue.DependencyFailed; }
        if (finalization is IDocumentSaveCompletionRetention)
        {
            using var observation = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
            entry = await RefreshCompletionFenceAsync(entry, observation.Token).ConfigureAwait(false);
        }
        if (observedCompleted is { } completed)
        {
            if ((completed & ~entry.Required) != 0 || (entry.Completed & ~completed) != 0)
                return FromEntry(entry, DocumentSaveIssue.InvalidReceipt);
            if (entry.Phase == DocumentSavePhase.ContentConfirmed && completed != entry.Completed)
            {
                try
                {
                    using var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
                    entry = await AdvanceAsync(entry, entry with { Completed = completed }, recordDeadline.Token).ConfigureAwait(false);
                }
                catch (Exception error)
                {
                    DiagnosticFailure(entry.OperationId, entry.Phase, error);
                    return FromEntry(entry with { Completed = completed }, DocumentSaveIssue.JournalUnavailable, DocumentSaveOutcome.OutcomeUnknown);
                }
            }
        }
        // Поздняя отмена не должна стирать уже зафиксированную закрытую группу. Этот конечный участок наблюдения
        // выполняет только существующее точное восстановление и работу журнала; группа, файл и необязательные действия не повторяются.
        using var observationDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
        var result = await RecoverCoreAsync(entry.OperationId, observationDeadline.Token).ConfigureAwait(false);
        if (observedCompleted is { } prefix && (prefix & ~result.Completed) != 0)
            return result with { Completed = result.Completed | prefix, Outcome = DocumentSaveOutcome.OutcomeUnknown };
        return result.IsComplete || issue == DocumentSaveIssue.None || result.Issue != DocumentSaveIssue.FinalizationIncomplete
            ? result : result with { Issue = issue };
    }

    /// <summary>Связывает проверку с фактическими исходными содержимым журнала, исполнителем и механизмом, а не угаданным положительным идентификатором изображения.</summary>
    private static void RequireJournalCompletionReview(DocumentSaveJournalEntry entry, DocumentSaveCompletionReview review)
    {
        if (review.OperationId != entry.OperationId || review.Required != entry.Required || review.Mode != entry.Mode ||
            review.StageToken != entry.StageToken || review.Content.Artifact != entry.Artifact ||
            review.Content.Properties.ActorId != entry.ActorId || !DocumentSaveJournalRules.MayHaveDispatched(entry) ||
            !DocumentSaveJournalRules.ConfirmsContent(entry, review.Content))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    }
    private async Task<DocumentSaveJournalEntry> RefreshCompletionFenceAsync(DocumentSaveJournalEntry entry, CancellationToken token)
    {
        var current = await journal.ReadAsync(entry.OperationId, token).ConfigureAwait(false)
            ?? throw new DocumentSaveOperationException(DocumentSaveIssue.JournalUnavailable);
        DocumentSaveJournalRules.Validate(current);
        if (current.Revision < entry.Revision || (entry.Completed & ~current.Completed) != 0 || current with
            { Revision = entry.Revision, Completed = entry.Completed, CompletionAttemptId = entry.CompletionAttemptId,
                CompletionAttemptClosed = entry.CompletionAttemptClosed } != entry)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return current;
    }
}
