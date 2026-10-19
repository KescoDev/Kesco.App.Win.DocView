using DocView.Domain;

namespace DocView.Application;

/// <summary>Восстановление точного идентификатора в той же последовательной очереди, что и принятые сохранения; скрытого повторного отправления нет.</summary>
public sealed partial class DocumentSaveCoordinator
{
    /// <summary>Проверяет устойчивые идентификаторы и содержимое без восстановления пользовательского ввода с персональными данными и без повторения записи.</summary>
    /// <remarks>Lost new identities require explicit reconciliation outside this API. Missing required metadata/persons
    /// need a fresh current review in a separately assigned finalization action; restart cannot guess those values.</remarks>
    private async Task<DocumentSaveResult> RecoverCoreAsync(Guid operationId, CancellationToken token, AcquisitionRecoveryCapture? acquisition = null)
    {
        var entry = await journal.ReadAsync(operationId, token).ConfigureAwait(false);
        if (entry is null) return MissingJournal(operationId);
        DocumentSaveJournalRules.Validate(entry);
        if (acquisition is not null && (entry.ActorId != acquisition.ActorId || entry.Backend != acquisition.Backend ||
            entry.AcquisitionFingerprint != acquisition.Fingerprint))
            return MissingJournal(operationId) with { Issue = DocumentSaveIssue.Denied };
        if (entry.Phase == DocumentSavePhase.Aborted)
        {
            (entry, bool cleanupRequired) = await ReleaseAndRecordAsync(entry).ConfigureAwait(false);
            return FromEntry(entry, entry.AbortIssue ?? DocumentSaveIssue.None) with { CleanupRequired = cleanupRequired };
        }
        if (!DocumentSaveJournalRules.MayHaveDispatched(entry) || entry.Identities is null)
            return FromEntry(entry, DocumentSaveIssue.ReconciliationRequired);
        try
        {
            var probe = await server.ProbeAsync(entry, token).ConfigureAwait(false);
            if (!DocumentSaveJournalRules.ConfirmsContent(entry, probe))
                return FromEntry(entry, DocumentSaveIssue.InvalidReceipt, DocumentSaveOutcome.OutcomeUnknown);
            // Точные наблюдения проверки сохраняются при поздней отмене вызывающего. Этот конечный участок только журналирования
            // не повторяет SQL, файловые и завершающие действия и не угадывает частные значения кандидата после перезапуска.
            using (var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10)))
            {
                if (entry.Phase == DocumentSavePhase.ServerReturned ||
                    entry.Phase == DocumentSavePhase.ContentConfirmed && probe!.Completed != entry.Completed)
                    entry = await AdvanceAsync(entry, entry with
                    {
                        Phase = DocumentSavePhase.ContentConfirmed,
                        Completed = probe!.Completed
                    }, recordDeadline.Token).ConfigureAwait(false);
                if (entry.Completed != entry.Required)
                    return FromEntry(entry, DocumentSaveIssue.FinalizationIncomplete);
                if (entry.Phase != DocumentSavePhase.Completed)
                {
                    if (entry.Phase != DocumentSavePhase.Finalized)
                        entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.Finalized }, recordDeadline.Token).ConfigureAwait(false);
                    entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.Completed }, recordDeadline.Token).ConfigureAwait(false);
                }
            }
            (entry, bool cleanupRequired) = await ReleaseAndRecordAsync(entry).ConfigureAwait(false);
            return FromEntry(entry, DocumentSaveIssue.None) with { CleanupRequired = cleanupRequired };
        }
        catch (Exception error)
        {
            DiagnosticFailure(entry.OperationId, entry.Phase, error);
            return FromEntry(entry, error is OperationCanceledException ? DocumentSaveIssue.Cancelled : DocumentSaveIssue.DependencyFailed,
                DocumentSaveOutcome.OutcomeUnknown);
        }
    }

    /// <summary>Сначала освобождает исходных владельцев, затем устойчиво снимает обязанность обнаружения с тем же идентификатором журнала.</summary>
    private async Task<(DocumentSaveJournalEntry Entry, bool CleanupRequired)> ReleaseAndRecordAsync(DocumentSaveJournalEntry entry)
    {
        if (!await ReleaseOwnedAsync(entry.OperationId).ConfigureAwait(false)) return (entry, true);
        if (!entry.CleanupPending) return (entry, false);
        try
        {
            using var deadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10));
            return (await AdvanceAsync(entry, entry with { CleanupPending = false }, deadline.Token).ConfigureAwait(false), false);
        }
        catch (Exception error) { DiagnosticFailure(entry.OperationId, entry.Phase, error); return (entry, true); }
    }
}
