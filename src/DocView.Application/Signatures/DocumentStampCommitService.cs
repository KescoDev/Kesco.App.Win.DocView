using System.Diagnostics;
using DocView.Domain;
using DocView.Imaging.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Actual stamp workflow outcome, including local dirty-state refusal and an uncertain external commit.</summary>
public enum DocumentStampCommitOutcome
{
    /// <summary>The provider returned a validated actual server row.</summary>
    Committed,
    /// <summary>Current capability does not permit placement.</summary>
    Denied,
    /// <summary>The captured source or page review changed.</summary>
    Conflict,
    /// <summary>An existing unsaved draft must be saved through B13 before placement.</summary>
    DraftDecisionRequired,
    /// <summary>A competing bounded owner operation prevented admission.</summary>
    Busy,
    /// <summary>Cancellation was observed before submission to the write provider.</summary>
    Cancelled,
    /// <summary>The operation failed with no uncertain write.</summary>
    Failed,
    /// <summary>A write might have committed; explicit fresh review is required before another attempt.</summary>
    Unknown
}

/// <summary>One stamp operation's completion; only Committed contains an actual signature receipt.</summary>
public sealed record DocumentStampCommitResult(DocumentStampCommitOutcome Outcome, DocumentSignatureReceipt? Receipt = null);

/// <summary>Typed reserved operation shared by initial pointer placement and explicit geometry-preserving history restore.</summary>
internal sealed record DocumentStampWriteRequest(DocumentSignatureSnapshot Baseline, DocumentStampPageReview Page,
    DocumentSignatureIntent Intent, DocumentStampWriteGuard Guard);

/// <summary>History restoration seam; ordinary signature insertion cannot bypass DB stamp guards.</summary>
public interface IDocumentStampHistoryRestorer
{
    /// <summary>Restores one own-actor removed stamp with current definition rights and the original geometry; no automatic retry.</summary>
    Task<DocumentStampCommitResult> RestoreAsync(DocumentSignatureSnapshot expected, DocumentPropertySignature removed, CancellationToken token);
}

/// <summary>Commits one captured stamp proposal through shared clean-source ownership and the guarded DB adapter.</summary>
/// <remarks>Caller owns the awaited task and immutable proposal. One 30-second deadline includes registry/queue,
/// fresh review and the provider; no UI context or automatic retries. Cancellation completion also waits for
/// already-running finite queue work/owned cleanup, rather than abandoning a request that could write later.
/// Registry blocks new editors and uses an
/// existing owner's queue through the write. Dirty content is refused until a real B13 save has occurred.
/// Confirmed receipts survive late cancellation; uncertain results require explicit reconciliation.</remarks>
public sealed partial class DocumentStampCommitService(DocumentEditingOwnerRegistry owners, DocumentStampOverlayService overlays,
    DocumentSignatureService signatures, IDocumentStampPlacementStore store, ILogger<DocumentStampCommitService> logger,
    DocumentStampCatalogService catalog) : IDocumentStampHistoryRestorer
{
    /// <summary>Attempts one admitted clean-source placement; it never opens a physical editor for a signed image.</summary>
    public Task<DocumentStampCommitResult> CommitAsync(DocumentStampPlacementProposal proposal, CancellationToken token)
    {
        Validate(proposal);
        var draft = proposal.Draft; var placement = proposal.Placement;
        var geometry = new DocumentSignatureGeometry(draft.Definition?.Id, proposal.Page.Page, placement.X, placement.Y, 100, 0);
        var intent = new DocumentSignatureIntent(draft.Kind, draft.Baseline.Properties.ActorId, false, false, geometry);
        var guard = new DocumentStampWriteGuard(proposal.Page.Rotation,
            draft.Kind == DocumentSignatureKind.Stamp ? draft.Encoded : ReadOnlyMemory<byte>.Empty, draft.Definition?.Caption);
        return RunAsync(new(draft.Baseline, proposal.Page, intent, guard), token);
    }

    /// <summary>Owns finite admission/write completion for both initial placement and history; records no private geometry/bytes.</summary>
    private async Task<DocumentStampCommitResult> RunAsync(DocumentStampWriteRequest request, CancellationToken token)
    {
        using var limit = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(30));
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, limit.Token);
        var watch = Stopwatch.StartNew(); var outcome = DocumentStampCommitOutcome.Failed;
        var operationId = Guid.NewGuid();
        try
        {
            var result = await owners.CommitStampAsync(request, this, linked.Token).ConfigureAwait(false);
            outcome = result.Outcome; return result;
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested)
        { outcome = token.IsCancellationRequested ? DocumentStampCommitOutcome.Cancelled : DocumentStampCommitOutcome.Failed; return new(outcome); }
        catch (Exception error)
        {
            try { logger.LogWarning("Stamp admission failed with {ExceptionType}", error.GetType().Name); } catch { }
            return new(DocumentStampCommitOutcome.Failed);
        }
        finally
        {
            try
            {
                logger.LogInformation("Stamp placement {OperationId} ended {Outcome} for document {DocumentId} image {ImageId} in {ElapsedMs} ms",
                operationId, outcome, request.Baseline.Scope.DocumentId, request.Baseline.Scope.ImageId, watch.ElapsedMilliseconds);
            }
            catch { }
        }
    }

    /// <summary>Acknowledges an explicitly reviewed fresh signing snapshot after Unknown; no stamp is retried or removed.</summary>
    /// <remarks>Parent must first show the refreshed signatures/result to the user. This verifies that review again,
    /// then lifts only the local uncertainty gate. An old frozen editor still must be closed/reopened explicitly.</remarks>
    public async Task<bool> AcknowledgeReconciliationAsync(DocumentSignatureSnapshot reviewed, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(reviewed);
        var current = await signatures.ReadAsync(reviewed.Scope, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (current is null || !reviewed.HasSameRevision(current)) return false;
        bool cleared = await owners.AcknowledgeStampReviewAsync(reviewed.Scope, token).ConfigureAwait(false);
        logger.LogInformation("Stamp uncertain outcome review acknowledged: {Accepted}; document {DocumentId} image {ImageId}",
            cleared, reviewed.Scope.DocumentId, reviewed.Scope.ImageId);
        return cleared;
    }

    /// <summary>Runs only while the registry/owner queue reserves this clean source; only this path calls the write port.</summary>
    internal async Task<DocumentStampCommitResult> WriteReservedAsync(DocumentStampWriteRequest request, CancellationToken token)
    {
        bool submitted = false;
        try
        {
            token.ThrowIfCancellationRequested();
            var expected = request.Baseline;
            var read = await overlays.ReadPageAsync(expected, request.Page.Page, token).ConfigureAwait(false);
            if (read.Outcome != DocumentStampReviewOutcome.Available)
                return new(read.Outcome == DocumentStampReviewOutcome.Denied ? DocumentStampCommitOutcome.Denied : DocumentStampCommitOutcome.Conflict);
            if (read.Review is not { } current || current.Page != request.Page.Page || current.Rotation != request.Page.Rotation ||
                !expected.HasSameRevision(current.Baseline) || !request.Page.Rows.SequenceEqual(current.Rows))
                return new(DocumentStampCommitOutcome.Conflict);
            var intent = request.Intent; var geometry = intent.Geometry!;
            if (!DocumentSignatureRules.CanAdd(expected, intent)) return new(DocumentStampCommitOutcome.Denied);
            token.ThrowIfCancellationRequested(); submitted = true;
            var receipt = await store.AddStampAsync(expected, intent, request.Guard, token).ConfigureAwait(false);
            DocumentSignatureService.ValidateReceipt(receipt, expected.Scope);
            if (receipt.Outcome != DocumentSignatureOutcome.Committed)
                return new(receipt.Outcome == DocumentSignatureOutcome.Denied ? DocumentStampCommitOutcome.Denied : DocumentStampCommitOutcome.Conflict);
            var row = receipt.Signature!;
            if (row.Kind != (byte)intent.Kind || row.ActorId != expected.Properties.ActorId || row.EmployeeForId != expected.Properties.ActorId ||
                row.StampId != geometry.StampId || row.Page != geometry.Page || row.X != geometry.X || row.Y != geometry.Y || row.Zoom != geometry.Zoom ||
                receipt.RemovedConfirmationTransactions != 0 || expected.Properties.Signatures.Any(x => x.Id == row.Id) ||
                receipt.Snapshot!.Properties.Signatures.SingleOrDefault(x => x.Id == row.Id) != row ||
                !receipt.Snapshot.Properties.Signatures.Where(x => x.Id != row.Id).SequenceEqual(expected.Properties.Signatures))
                throw new InvalidDataException("Invalid stamp receipt.");
            // The server owns the actual stamp angle. Do not require it to equal the requested initial zero.
            return new(DocumentStampCommitOutcome.Committed, receipt);
        }
        catch (DocumentSignatureException error)
        { return new(error.MayHaveCommitted ? DocumentStampCommitOutcome.Unknown : DocumentStampCommitOutcome.Failed); }
        catch (OperationCanceledException) when (!submitted && token.IsCancellationRequested)
        { return new(DocumentStampCommitOutcome.Cancelled); }
        catch (Exception error)
        {
            try { logger.LogWarning("Stamp reserved operation failed with {ExceptionType}; submitted {Submitted}", error.GetType().Name, submitted); } catch { }
            return new(submitted ? DocumentStampCommitOutcome.Unknown : DocumentStampCommitOutcome.Failed);
        }
    }

    /// <summary>Rejects mismatched previews and unsupported captured placement before reserving a source or touching a provider.</summary>
    private static void Validate(DocumentStampPlacementProposal proposal)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        var draft = proposal.Draft; var page = proposal.Page; var view = proposal.PageView; var placement = proposal.Placement;
        if (draft is null || page is null || view is null || placement is null || draft.Baseline.Scope.ImageId is not > 0 ||
            draft.Kind is not (DocumentSignatureKind.Stamp or DocumentSignatureKind.Internal) || !draft.Baseline.HasSameRevision(page.Baseline) ||
            page.Page <= 0 || page.Rows.IsDefault || view.PageIndex != page.Page - 1 || page.Rotation != view.QuarterTurns * 90 ||
            placement.SavedPageRotation != page.Rotation || placement.StampRotation != 0 ||
            draft.Encoded.Length is < 1 or > DocumentStampCatalogService.MaximumAppearanceBytes ||
            (draft.Kind == DocumentSignatureKind.Stamp ? draft.Definition is not { Id: > 0, CanPlace: true } : draft.Definition is not null))
            throw new ArgumentException("Invalid captured stamp proposal.");
        view.Validate(); _ = StampGeometry.BitmapToPage(view.Page, draft.Bitmap, placement);
    }
}
