using DocView.Domain;

namespace DocView.Application;

/// <summary>Fresh source review for a distinct remainder replacement, separate from the first saved document.</summary>
/// <remarks>Private current/source facts remain UI review data, never operational log content or server authority.
/// ChangedRequisites calls for explicit review; preparation still lends only the owner's exact pinned request.</remarks>
public sealed record DocumentSaveRemainderReplacementReview(DocumentSaveRemainder Remainder,
    DocumentSaveRequest Request, bool ChangedRequisites)
{
    /// <summary>Excludes private requisites/source fingerprints from accidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderReplacementReview);
}

/// <summary>Original-image review, one second submit and exact recovery in the captured backend namespace.</summary>
/// <remarks>Native captures the original main flag and local timestamp for the full remainder RPC;
/// it cannot silently select the reduced ordinary-image file update. A local path grants no archive authority.
/// Fresh access requires the original exact image revision; a changed document gets a new immutable review.
/// The registry reserves the unchanged captured editor or its atomic absence through the observed write outcome;
/// a retained live graph is never closed or checkpointed by this subset replacement.
/// One decision gate/five-minute deadline is shared with remainder discard/copy; no automatic second retry,
/// source checkpoint, acquisition cleanup or first-save resubmission. Cancellation after submit keeps exact
/// reconciliation ownership. The caller owns awaited tasks; the runtime owns/drains coordinator and remainder services.</remarks>
public sealed class DocumentSaveRemainderReplacement(DocumentReadContext origin, DocumentSaveRemainders remainders,
    DocumentEditingAccessService access, IDocumentSaveAdmission admission, DocumentSaveCoordinator saves,
    DocumentEditingOwnerRegistry editingOwners, IDocumentContentReader? content = null)
{
    private readonly DocumentReadContext context = origin ?? throw new ArgumentNullException(nameof(origin));
    private readonly DocumentSaveBackend backend = origin is SimulatorDocumentContext ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive;
    private readonly DocumentSaveRemainders ownership = remainders ?? throw new ArgumentNullException(nameof(remainders));
    private readonly DocumentEditingAccessService currentAccess = access ?? throw new ArgumentNullException(nameof(access));
    private readonly IDocumentSaveAdmission targetAdmission = admission ?? throw new ArgumentNullException(nameof(admission));
    private readonly DocumentSaveCoordinator coordinator = saves ?? throw new ArgumentNullException(nameof(saves));
    private readonly DocumentEditingOwnerRegistry owners = editingOwners ?? throw new ArgumentNullException(nameof(editingOwners));

    /// <summary>Reads first completion and current original-image facts, then pins a new second request without staging or writing.</summary>
    public async Task<DocumentSaveRemainderReplacementReview> ReviewAsync(Guid firstOperationId, CancellationToken token)
    {
        var remainder = await ownership.ReadConfirmedAsync(firstOperationId, token).ConfigureAwait(false);
        if (remainder.Backend != backend || remainder.Source.Baseline.Origin != context)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var checkedAccess = await currentAccess.ReadAsync(context, remainder.Source.Baseline.Image, token).ConfigureAwait(false);
        var current = Available(checkedAccess);
        NativeRemainderParameters? native = null;
        if (backend == DocumentSaveBackend.NativeArchive)
        {
            if (content is null) throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
            var images = await content.ReadAsync(context, current.Image.DocumentId, token).ConfigureAwait(false);
            if (images is null || images.Images.SingleOrDefault(image => image.ImageId == current.Image.ImageId) != current.Image)
                throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
            _ = Available(await currentAccess.RecheckAsync(current, token).ConfigureAwait(false));
            native = new(images.MainImageId == current.Image.ImageId, DateTime.Now);
        }
        var request = await ownership.CaptureReplacementAsync(firstOperationId, current, token, native).ConfigureAwait(false);
        await CheckAdmissionAsync(request, token).ConfigureAwait(false);
        return new(remainder, request, !remainder.Source.Baseline.Properties.HasSameRevision(current.Properties));
    }

    /// <summary>Whether a second submit has happened; callers must use readonly recovery instead of creating another review.</summary>
    public bool HasSubmitted(Guid firstOperationId) => ownership.HasSubmittedReplacement(firstOperationId);
    /// <summary>Actual retained second response for a reopened decision window; null requires exact recovery after submit.</summary>
    public DocumentSaveResult? LastObserved(Guid firstOperationId) => ownership.LastReplacementResult(firstOperationId);
    /// <summary>Whether actual pre-admission rejection has confirmed cleanup permission; missing-journal guesses always return false.</summary>
    public bool HasConfirmedNoEffects(Guid firstOperationId) => ownership.HasConfirmedReplacementNoEffects(firstOperationId);

    /// <summary>Rechecks an explicitly approved review and reserves an owner-free image before its one observed second submit.</summary>
    public Task<DocumentSaveResult> SubmitAsync(DocumentSaveRemainderReplacementReview review, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(review); review.Request.Validate();
        if (review.Request.Source is not PreparedRemainderDocumentSaveSource source ||
            source.FirstOperationId != review.Remainder.FirstOperationId || source.Baseline.Origin != context ||
            review.Remainder.Backend != backend)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        return ownership.RunReplacementAsync(source.FirstOperationId, async ct =>
        {
            await using var reservation = await owners.ReserveCapturedRemainderReplacementAsync(review.Remainder.Source, source.Baseline, ct).ConfigureAwait(false);
            var disposition = EditingRemainderReplacementOutcome.ProvenNoWrite;
            try
            {
                _ = Available(await currentAccess.RecheckAsync(source.Baseline, ct).ConfigureAwait(false));
                await CheckAdmissionAsync(review.Request, ct).ConfigureAwait(false); ct.ThrowIfCancellationRequested();
                await ownership.MarkReplacementSubmittedAsync(review.Request, ct).ConfigureAwait(false);
                // From this point an interrupted coordinator observation cannot prove that source bytes stayed unchanged.
                disposition = EditingRemainderReplacementOutcome.OutcomeUnknown;
                var result = await coordinator.SubmitAsync(review.Request, ct).ConfigureAwait(false);
                ValidateResult(review.Request, result);
                disposition = result.Phase is DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed
                    ? EditingRemainderReplacementOutcome.ContentConfirmed
                    : result.Phase == DocumentSavePhase.Aborted || result.Phase == DocumentSavePhase.Accepted &&
                        result.Outcome is DocumentSaveOutcome.Rejected or DocumentSaveOutcome.NotStarted
                        ? EditingRemainderReplacementOutcome.ProvenNoWrite : EditingRemainderReplacementOutcome.OutcomeUnknown;
                await ownership.ObserveReplacementResultAsync(review.Request, result, ct).ConfigureAwait(false);
                return result;
            }
            finally
            {
                // Caller cancellation cannot discard a physical confirmation or release a live source as editable.
                await reservation.FinishAsync(disposition, CancellationToken.None).ConfigureAwait(false);
            }
        }, token);
    }

    /// <summary>Reads only the pinned exact second operation; no owner reservation, source overwrite, cleanup or dispatch replay.</summary>
    public Task<DocumentSaveResult> RecoverAsync(Guid firstOperationId, CancellationToken token) =>
        ownership.RunReplacementAsync(firstOperationId, async ct =>
        {
            var request = ownership.GetSubmittedReplacement(firstOperationId);
            if (ownership.LastReplacementResult(firstOperationId) is { } observed &&
                (observed.IsComplete || observed.Phase == DocumentSavePhase.Aborted ||
                    observed is { Outcome: DocumentSaveOutcome.Rejected, Phase: DocumentSavePhase.Accepted }))
            {
                await ownership.PersistReplacementRejectionAsync(firstOperationId, ct).ConfigureAwait(false);
                return observed;
            }
            var result = await coordinator.RecoverAsync(request.OperationId, ct).ConfigureAwait(false);
            ValidateRecoveredResult(request, result); ownership.ObserveRecoveredReplacementResult(firstOperationId, request, result); return result;
        }, token);

    private async Task CheckAdmissionAsync(DocumentSaveRequest request, CancellationToken token)
    {
        var result = await targetAdmission.CheckAsync(request, token).ConfigureAwait(false);
        if (result.Backend != backend)
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
        var issue = result.Check(request);
        if (issue != DocumentSaveIssue.None || !result.RequiredConfirmations.IsEmpty)
            throw new DocumentSaveOperationException(issue == DocumentSaveIssue.None ? DocumentSaveIssue.ReviewRequired : issue);
    }
    private static DocumentEditingAccess Available(DocumentEditingAccessCheck value) => value.Availability switch
    {
        DocumentEditingAvailability.Available when value.Access is not null => value.Access,
        DocumentEditingAvailability.Denied or DocumentEditingAvailability.SignedReadOnly =>
            throw new DocumentSaveOperationException(DocumentSaveIssue.Denied),
        _ => throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict)
    };
    /// <summary>Checks actual second result identity/provenance; a returned ID alone can never clear the remainder.</summary>
    private static void ValidateResult(DocumentSaveRequest request, DocumentSaveResult result)
    {
        if (result.OperationId != request.OperationId || result.Backend != BackendFor(request.Source.CapturedEditingBaseline()!.Origin) || result.Required != request.Required ||
            result.Phase is DocumentSavePhase.ContentConfirmed or DocumentSavePhase.Finalized or DocumentSavePhase.Completed &&
                (result.Identities?.DocumentId != request.Intent.DocumentId || result.Identities?.ImageId != request.Intent.ImageId) ||
            result.IsComplete && (result.Issue != DocumentSaveIssue.None || result.Completed != result.Required ||
                result.Identities?.DocumentId != request.Intent.DocumentId || result.Identities?.ImageId != request.Intent.ImageId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    }

    /// <summary>Checks observation-only restart capture, including actual saved targets, without manufacturing an executable request.</summary>
    private static void ValidateRecoveredResult(DocumentSaveRemainderSecondCapture capture, DocumentSaveResult result)
    {
        if (result.OperationId != capture.OperationId || result.Backend != capture.Backend ||
            result.Required != DocumentSaveRequiredSteps.PropertiesAndPersons || result.IsComplete &&
            (result.Issue != DocumentSaveIssue.None || result.Completed != result.Required ||
             result.Identities?.DocumentId != capture.Baseline.Image.DocumentId || result.Identities?.ImageId != capture.Baseline.Image.ImageId))
            throw new DocumentSaveOperationException(DocumentSaveIssue.InvalidReceipt);
    }
    private static DocumentSaveBackend BackendFor(DocumentReadContext origin) => origin is SimulatorDocumentContext
        ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive;
}
