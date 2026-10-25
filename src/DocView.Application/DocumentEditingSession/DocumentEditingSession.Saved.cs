using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

internal sealed record AdoptSavedArchiveBaseline(Guid OperationId, Guid DraftId, long SavedRevision, DocumentEditingAccess Previous,
    DocumentSaveArtifact Artifact, DocumentSaveJournalEntry Completed,
    Func<CancellationToken, Task<DocumentSaveProbe?>> Verify) : EditingRequest;

public sealed partial class DocumentEditingSession
{
    private bool savedSourceRotationsFrozen;
    private readonly Dictionary<Guid, (long Revision, DocumentEditingState.Checkpoint Checkpoint, Dictionary<int, int> Rotations)> preparedCheckpoints = [];
    private static bool SameArchiveAccess(DocumentEditingAccess? first, DocumentEditingAccess second) => first is not null &&
        first.Origin == second.Origin && first.Image == second.Image && first.Properties.ActorId == second.Properties.ActorId &&
        first.Properties.DocumentId == second.Properties.DocumentId && first.Properties.HasSameRevision(second.Properties);

    private async Task<EditingRequestResult> AdoptSavedArchiveBaselineAsync(AdoptSavedArchiveBaseline request, CancellationToken token)
    {
        if (remainderSourceStale || request.DraftId != DraftId || !SameArchiveAccess(access, request.Previous) ||
            !preparedCheckpoints.TryGetValue(request.OperationId, out var prepared) || prepared.Revision != request.SavedRevision ||
            sourceAuthority is not ArchivedEditingSourceAuthority archive || !completeDisplayRotations)
            return new(EditingRequestOutcome.StateChanged, Capture());
        var fresh = await archive.ReadSavedReplacementAsync(request.Artifact, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (fresh.Availability != DocumentEditingAvailability.Available || fresh.Access is not { } current)
        {
            availability = fresh.Availability;
            return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage());
        }
        var confirmed = await request.Verify(token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (!DocumentSaveJournalRules.ConfirmsContent(request.Completed, confirmed) || confirmed!.Image != current.Image ||
            !confirmed.Properties.HasSameRevision(current.Properties))
        {
            availability = DocumentEditingAvailability.Conflict;
            return new(EditingRequestOutcome.Unavailable, Capture(), AvailabilityMessage());
        }
        // Original immutable artifacts still back every history branch; stored rotations of the new
        // baked image must never be installed against those original source page indices.
        savedSourceRotationsFrozen = true;
        thumbnailRotations.Clear();
        foreach (var pair in prepared.Rotations) thumbnailRotations.Add(pair.Key, pair.Value);
        archive.AdoptSavedReplacement(current); access = current;
        availability = DocumentEditingAvailability.Available;
        graph.AdoptCheckpoint(prepared.Checkpoint);
        preparedCheckpoints.Remove(request.OperationId);
        capturedGraph = null; renditionCache.RemoveOwner(renditionOwner);
        // Receipt and checkpoint are already applied. Cleanup failure cannot turn them into a
        // retryable baseline adoption; the session retains and later drains its owned resources.
        try { await InvalidatePreparedOutputAsync().ConfigureAwait(false); }
        catch (Exception error) { logger.LogWarning("Saved editor output cleanup failed with {ExceptionType}", error.GetType().Name); }
        return new(EditingRequestOutcome.Applied, Capture());
    }
}
