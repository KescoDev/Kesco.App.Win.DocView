using DocView.Domain;

namespace DocView.Application;

/// <summary>Exact-ID recovery in the same serialized queue as accepted saves; no hidden resubmission path.</summary>
public sealed partial class DocumentSaveCoordinator
{
    /// <summary>Probes durable identities and content without reconstructing PII-bearing user input or replaying writes.</summary>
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
        if (entry.Phase == DocumentSavePhase.Completed)
        {
            await NotifyContentAsync(entry).ConfigureAwait(false);
            await CompleteEditorAsync(entry).ConfigureAwait(false);
            // This is the original durable completion receipt, not a fresh read/file capability.
            // Cleanup can already have removed the private stage/evidence needed by ProbeAsync.
            // Only retry the outstanding owned cleanup; never repeat content or finalization.
            if (entry.CleanupPending)
            {
                (entry, bool cleanupRequired) = await ReleaseAndRecordAsync(entry).ConfigureAwait(false);
                return FromEntry(entry, DocumentSaveIssue.None) with { CleanupRequired = cleanupRequired };
            }
            return FromEntry(entry, DocumentSaveIssue.None);
        }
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
            // Exact probe observations survive late caller cancellation. This finite journal-only section
            // never replays SQL/file/finalization actions or guesses private candidate values after restart.
            using (var recordDeadline = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(10)))
            {
                if (entry.Phase == DocumentSavePhase.ServerReturned ||
                    entry.Phase == DocumentSavePhase.ContentConfirmed && probe!.Completed != entry.Completed)
                    entry = await AdvanceAsync(entry, entry with
                    {
                        Phase = DocumentSavePhase.ContentConfirmed,
                        Completed = probe!.Completed
                    }, recordDeadline.Token).ConfigureAwait(false);
                await NotifyContentAsync(entry).ConfigureAwait(false);
                if (entry.Completed != entry.Required)
                    return FromEntry(entry, DocumentSaveIssue.FinalizationIncomplete);
                if (entry.Phase != DocumentSavePhase.Completed)
                {
                    if (entry.Phase != DocumentSavePhase.Finalized)
                        entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.Finalized }, recordDeadline.Token).ConfigureAwait(false);
                    entry = await AdvanceAsync(entry, entry with { Phase = DocumentSavePhase.Completed }, recordDeadline.Token).ConfigureAwait(false);
                }
            }
            await CompleteEditorAsync(entry).ConfigureAwait(false);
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

    /// <summary>Releases original owners first, then durably removes the discovery obligation under the same journal identity.</summary>
    private async Task<(DocumentSaveJournalEntry Entry, bool CleanupRequired)> ReleaseAndRecordAsync(DocumentSaveJournalEntry entry)
    {
        // Native editor adoption independently verifies the current physical artifact against this
        // owned evidence. A transient failure must retain that evidence for explicit completion retry.
        // Durable Completed remains authoritative; neither save dispatch nor finalization is repeated.
        if (entry.Phase == DocumentSavePhase.Completed && editorCompletionFailures.Contains(entry.OperationId))
            return (entry, entry.CleanupPending);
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
