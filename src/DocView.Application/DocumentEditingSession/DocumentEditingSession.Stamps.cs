namespace DocView.Application;

/// <summary>Internal typed queue operation from the registry; public UI cannot submit callbacks or bypass source reservation.</summary>
internal sealed record CommitEditingStamp(DocumentStampWriteRequest Request, DocumentStampCommitService Executor) : EditingRequest;

public sealed partial class DocumentEditingSession
{
    /// <summary>Checks clean state and performs the external write at one queue position, before any later edit can run.</summary>
    /// <remarks>Physical editing may be forbidden by a new stamp; successful/uncertain writes freeze the old baseline.
    /// No graph reset, automatic discard or provisional ID. A confirmed receipt survives cancellation and output cleanup.</remarks>
    private async Task<EditingRequestResult> CommitStampAsync(CommitEditingStamp request, CancellationToken token)
    {
        if (graph.IsDirty) return new(EditingRequestOutcome.DraftDecisionRequired, Capture())
        { StampCommit = new(DocumentStampCommitOutcome.DraftDecisionRequired) };
        var expected = request.Request.Baseline;
        if (access is null || availability != DocumentEditingAvailability.Available || access.Origin != expected.Scope.Origin ||
            access.Image.DocumentId != expected.Scope.DocumentId || access.Image.ImageId != expected.Scope.ImageId ||
            !access.Properties.HasSameRevision(expected.Properties))
            return new(EditingRequestOutcome.StateChanged, Capture()) { StampCommit = new(DocumentStampCommitOutcome.Conflict) };
        var result = await request.Executor.WriteReservedAsync(request.Request, token).ConfigureAwait(false);
        if (result.Outcome is DocumentStampCommitOutcome.Committed or DocumentStampCommitOutcome.Unknown or
            DocumentStampCommitOutcome.Conflict or DocumentStampCommitOutcome.Denied)
        {
            availability = result.Outcome switch
            {
                DocumentStampCommitOutcome.Committed => DocumentEditingAvailability.SignedReadOnly,
                DocumentStampCommitOutcome.Denied => DocumentEditingAvailability.Denied,
                _ => DocumentEditingAvailability.Conflict
            };
            renditionCache.RemoveOwner(renditionOwner);
            // Cleanup failures are already observed by the provider; they cannot erase the actual mutation receipt.
            try { await InvalidatePreparedOutputAsync().ConfigureAwait(false); } catch { }
        }
        return new(EditingRequestOutcome.Unchanged, Capture()) { StampCommit = result };
    }
}
