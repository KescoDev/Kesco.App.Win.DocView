using DocView.Domain;

namespace DocView.Application;

/// <summary>Strict recovery-record shape checks shared by orchestration and durable technical adapters.</summary>
/// <remarks>A valid record proves recorded observations only; it does not grant current access or server idempotency.</remarks>
public static class DocumentSaveJournalRules
{
    /// <summary>Compares every durable field, including printed IDs by value after independent journal reads.</summary>
    public static bool HasSameRecord(DocumentSaveJournalEntry first, DocumentSaveJournalEntry second)
    {
        ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(second);
        // ImmutableArray record equality compares its backing storage. Normalize only that one field,
        // after checking its full ordered content; generated record equality still covers every other field.
        return !first.ReplacedPrintedImageIds.IsDefault && !second.ReplacedPrintedImageIds.IsDefault &&
            first.ReplacedPrintedImageIds.SequenceEqual(second.ReplacedPrintedImageIds) &&
            first == second with { ReplacedPrintedImageIds = first.ReplacedPrintedImageIds };
    }
    /// <summary>Binds one executable native dispatch to the already durable exact intent, never a guessed main pointer.</summary>
    public static void RequireNativeDispatch(DocumentSaveRequest request, DocumentSaveStage stage, DocumentSaveJournalEntry expected)
    {
        request.Validate(); Validate(expected);
        if (expected.Backend != DocumentSaveBackend.NativeArchive || expected.Phase != DocumentSavePhase.DispatchIntent ||
            expected.OperationId != request.OperationId || expected.ActorId != request.ActorId || expected.Mode != request.Intent.Mode ||
            expected.ArchiveId != request.Intent.ArchiveId || expected.ArchiveId != stage.ArchiveId || expected.StageToken != stage.Token ||
            expected.Artifact != stage.Artifact || expected.TargetDocumentId != request.Intent.DocumentId ||
            expected.TargetImageId != request.Intent.ImageId || expected.Required != request.Required ||
            request.Intent.Mode == DocumentSaveMode.ReplaceImage && expected.ReplacementMain is null ||
            !expected.ReplacedPrintedImageIds.SequenceEqual((request.PrintedReplacementInventory?.Images ?? []).Select(image => image.ImageId).Order()))
            throw new InvalidDataException("Native dispatch differs from durable intent.");
    }
    /// <summary>Whether the record crosses the durable dispatch barrier and forbids automatic resubmission.</summary>
    public static bool MayHaveDispatched(DocumentSaveJournalEntry entry) => entry.Phase is
        DocumentSavePhase.DispatchIntent or DocumentSavePhase.ServerReturned or DocumentSavePhase.ContentConfirmed or
        DocumentSavePhase.Finalized or DocumentSavePhase.Completed;

    /// <summary>Rejects impossible or partial identity/phase combinations before recovery uses their evidence.</summary>
    public static void Validate(DocumentSaveJournalEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        const DocumentSaveRequiredSteps all = DocumentSaveRequiredSteps.PropertiesAndPersons |
            DocumentSaveRequiredSteps.Links | DocumentSaveRequiredSteps.FaxAssociation;
        bool staged = entry.Phase is DocumentSavePhase.Staged || MayHaveDispatched(entry);
        bool returned = entry.Phase is DocumentSavePhase.ServerReturned or DocumentSavePhase.ContentConfirmed or
            DocumentSavePhase.Finalized or DocumentSavePhase.Completed;
        if (entry.AbortIssue is { } abort && (entry.Phase != DocumentSavePhase.Aborted || !Enum.IsDefined(abort) || abort == DocumentSaveIssue.None) ||
            !DocumentSaveAcquisitionCorrelation.ValidEnvelope(entry.CompletionRecoveryEnvelope) || entry.CompletionAttemptId == Guid.Empty ||
            entry.CompletionAttemptClosed && entry.CompletionAttemptId is null || entry.CompletionAttemptId is not null && entry.CompletionRecoveryEnvelope is null ||
            entry.CompletionAttemptId is not null && entry.Phase is not (DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed) ||
            !DocumentSaveAcquisitionCorrelation.Valid(entry.AcquisitionFingerprint) || !DocumentSaveAcquisitionCorrelation.ValidEnvelope(entry.AcquisitionRecoveryEnvelope) ||
            entry.AcquisitionRecoveryEnvelope is not null && entry.AcquisitionFingerprint is null || entry.OperationId == Guid.Empty || entry.Revision < 0 || entry.ActorId <= 0 || entry.ArchiveId <= 0 ||
            !Enum.IsDefined(entry.Mode) || !Enum.IsDefined(entry.Phase) || !Enum.IsDefined(entry.Backend) || entry.ExpectedImage is null ||
            entry.TargetDocumentId is <= 0 || entry.TargetImageId is <= 0 ||
            (entry.Mode == DocumentSaveMode.NewDocument ? entry.TargetDocumentId is not null : entry.TargetDocumentId is null) ||
            (entry.Mode == DocumentSaveMode.ReplaceImage ? entry.TargetImageId is null : entry.TargetImageId is not null) ||
            (entry.Required & ~all) != 0 || (entry.Required & DocumentSaveRequiredSteps.PropertiesAndPersons) == 0 ||
            (entry.Completed & ~entry.Required) != 0 || entry.StageToken == Guid.Empty ||
            staged && (entry.StageToken is null || entry.Artifact is null) ||
            returned && entry.Identities is null || !returned && entry.Identities is not null ||
            entry.Phase == DocumentSavePhase.Prepared && (entry.Artifact is null || entry.StageToken is not null) ||
            entry.Phase == DocumentSavePhase.Accepted && (entry.Artifact is not null || entry.StageToken is not null) ||
            entry.Phase is DocumentSavePhase.Finalized or DocumentSavePhase.Completed && entry.Completed != entry.Required ||
            entry.Phase is DocumentSavePhase.Accepted or DocumentSavePhase.Prepared or DocumentSavePhase.Staged or
                DocumentSavePhase.DispatchIntent or DocumentSavePhase.ServerReturned or DocumentSavePhase.Aborted &&
                entry.Completed != DocumentSaveRequiredSteps.None)
            throw new InvalidDataException("Invalid save recovery record.");
        entry.Artifact?.Validate(); entry.Identities?.Validate();
        entry.ExpectedImage.Validate();
        if (entry.ReplacementMain is { } main && (main.ImageId is <= 0 || entry.Mode != DocumentSaveMode.ReplaceImage ||
            entry.Backend != DocumentSaveBackend.NativeArchive)) throw new InvalidDataException("Invalid replacement main observation.");
        if (entry.NoDispatchRejection && (entry.Phase is not (DocumentSavePhase.Accepted or DocumentSavePhase.Aborted) ||
            entry.Artifact is not null || entry.StageToken is not null || entry.Identities is not null || entry.CleanupPending))
            throw new InvalidDataException("Invalid no-dispatch allocation fence.");
        if (entry.ReplacedPrintedImageIds.IsDefault || entry.ReplacedPrintedImageIds.Length > 10000 ||
            entry.ReplacedPrintedImageIds.Any(id => id <= 0) ||
            entry.ReplacedPrintedImageIds.Distinct().Count() != entry.ReplacedPrintedImageIds.Length ||
            !entry.ReplacedPrintedImageIds.IsEmpty && (entry.Mode != DocumentSaveMode.PrintedForm || entry.ExpectedImage.PrintedFormId is null))
            throw new InvalidDataException("Invalid printed replacement journal facts.");
        // Preserve even unexpected positive response IDs as observations for reconciliation.
        // Only ConfirmsContent may bind them to the approved destination/source.
    }

    /// <summary>Checks an exact authorized probe against all physical staged facts and positive canonical identities.</summary>
    public static bool ConfirmsContent(DocumentSaveJournalEntry entry, DocumentSaveProbe? probe)
    {
        Validate(entry);
        if (probe is null) return false;
        probe.Identities.Validate(); probe.Artifact.Validate();
        if (probe.Image is null || probe.Properties is null) return false;
        return MayHaveDispatched(entry) && entry.Backend == probe.Backend && entry.Identities == probe.Identities && probe.ArchiveId == entry.ArchiveId &&
            (entry.TargetDocumentId is null || entry.TargetDocumentId == probe.Identities.DocumentId) &&
            (entry.TargetImageId is null || entry.TargetImageId == probe.Identities.ImageId) &&
            entry.Artifact is { } expected && probe.ContentConfirmed && expected.Format == probe.Artifact.Format &&
            expected.Pages == probe.Artifact.Pages && expected.Bytes == probe.Artifact.Bytes &&
            string.Equals(expected.Sha256, probe.Artifact.Sha256, StringComparison.OrdinalIgnoreCase) &&
            probe.Image.ImageId == probe.Identities.ImageId && probe.Image.DocumentId == probe.Identities.DocumentId &&
            probe.Image.Format == (expected.Format == EditingOutputFormat.Pdf ? "PDF" : "TIF") &&
            probe.Image.Pages == expected.Pages && probe.Image.Bytes == expected.Bytes && probe.Image.ModifiedBy == entry.ActorId &&
            probe.Properties.DocumentId == probe.Identities.DocumentId && probe.Properties.ActorId == entry.ActorId &&
            probe.Image.PrintedFormId == entry.ExpectedImage.PrintedFormId && probe.Image.OriginalStorageId == entry.ExpectedImage.OriginalStorageId &&
            (!entry.ExpectedImage.MustBeMain || probe.MainImageId == probe.Image.ImageId) &&
            (entry.ReplacementMain is null || probe.MainImageId == entry.ReplacementMain.ImageId) &&
            (probe.Completed & ~entry.Required) == 0 && (probe.Completed & entry.Completed) == entry.Completed;
    }

    /// <summary>Checks forward-only conditional updates without altering immutable request/provenance/integrity facts.</summary>
    /// <remarks>Only a caller with proven no-effects may request DispatchIntent→Aborted. The journal does not
    /// establish that proof itself; this edge cannot be used to infer retry permission after a transport error.</remarks>
    public static void ValidateTransition(DocumentSaveJournalEntry? before, DocumentSaveJournalEntry next)
    {
        Validate(next);
        if (before is null)
        {
            if (next.Revision != 0 || next.Phase != DocumentSavePhase.Accepted)
                throw new InvalidDataException("Journal creation must precede preparation.");
            return;
        }
        Validate(before);
        bool allowed = (before.Phase, next.Phase) switch
        {
            (DocumentSavePhase.Accepted, DocumentSavePhase.Prepared or DocumentSavePhase.Aborted) => true,
            (DocumentSavePhase.Prepared, DocumentSavePhase.Staged or DocumentSavePhase.Aborted) => true,
            (DocumentSavePhase.Staged, DocumentSavePhase.DispatchIntent or DocumentSavePhase.Aborted) => true,
            (DocumentSavePhase.DispatchIntent, DocumentSavePhase.ServerReturned or DocumentSavePhase.Aborted) => true,
            (DocumentSavePhase.ServerReturned, DocumentSavePhase.ContentConfirmed) => true,
            (DocumentSavePhase.ContentConfirmed, DocumentSavePhase.Finalized) => true,
            (DocumentSavePhase.ContentConfirmed, DocumentSavePhase.ContentConfirmed) =>
                next.Completed != before.Completed || before.CompletionAttemptId != next.CompletionAttemptId || before.CompletionAttemptClosed != next.CompletionAttemptClosed,
            (DocumentSavePhase.Finalized, DocumentSavePhase.Completed) => true,
            (DocumentSavePhase.Completed, DocumentSavePhase.Completed) or (DocumentSavePhase.Aborted, DocumentSavePhase.Aborted) =>
                before.CleanupPending && !next.CleanupPending,
            _ => false
        };
        if (!allowed || before.OperationId != next.OperationId || next.Revision != checked(before.Revision + 1) ||
            before.AbortIssue != next.AbortIssue && (before.Phase == DocumentSavePhase.Aborted || next.Phase != DocumentSavePhase.Aborted) ||
            before.AcquisitionFingerprint != next.AcquisitionFingerprint || before.AcquisitionRecoveryEnvelope != next.AcquisitionRecoveryEnvelope ||
            before.CompletionRecoveryEnvelope != next.CompletionRecoveryEnvelope || !ValidCompletionFence(before, next) ||
            before.CleanupPending != next.CleanupPending && !(before.CleanupPending && !next.CleanupPending &&
                before.Phase == next.Phase && next.Phase is DocumentSavePhase.Completed or DocumentSavePhase.Aborted) ||
            before.ActorId != next.ActorId || before.Backend != next.Backend || before.Mode != next.Mode || before.ExpectedImage != next.ExpectedImage ||
            !before.ReplacedPrintedImageIds.SequenceEqual(next.ReplacedPrintedImageIds) ||
            before.NoDispatchRejection != next.NoDispatchRejection ||
            before.ReplacementMain != next.ReplacementMain ||
            before.ArchiveId != next.ArchiveId || before.TargetDocumentId != next.TargetDocumentId ||
            before.TargetImageId != next.TargetImageId || before.Required != next.Required ||
            (before.Completed & ~next.Completed) != 0 ||
            before.Artifact is not null && before.Artifact != next.Artifact ||
            before.StageToken is not null && before.StageToken != next.StageToken ||
            before.Identities is not null && before.Identities != next.Identities)
            throw new InvalidDataException("Invalid conditional journal transition.");
    }
    private static bool ValidCompletionFence(DocumentSaveJournalEntry before, DocumentSaveJournalEntry next)
    {
        if (before.CompletionAttemptId == next.CompletionAttemptId)
            return !before.CompletionAttemptClosed || next.CompletionAttemptClosed;
        return next.Phase == DocumentSavePhase.ContentConfirmed && before.Phase == DocumentSavePhase.ContentConfirmed &&
            next.CompletionAttemptId is not null && !next.CompletionAttemptClosed &&
            (before.CompletionAttemptId is null || before.CompletionAttemptClosed) && before.Completed != before.Required && next.Completed == before.Completed;
    }
}
