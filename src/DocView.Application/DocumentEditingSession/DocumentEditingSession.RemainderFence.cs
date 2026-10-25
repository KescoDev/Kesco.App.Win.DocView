using DocView.Domain;
using System.Threading.Channels;

namespace DocView.Application;

/// <summary>Observed physical outcome; none of these dispositions checkpoints a selected-page source draft.</summary>
public enum EditingRemainderReplacementOutcome
{
    /// <summary>The provider proved that dispatch did not change content.</summary>
    ProvenNoWrite,
    /// <summary>The separate remainder physically replaced the archived source.</summary>
    ContentConfirmed,
    /// <summary>Dispatch may have changed content and cannot be retried from this draft.</summary>
    OutcomeUnknown
}

internal sealed record BeginRemainderReplacementFence(Guid Fence, EditingDocumentSaveSource Original,
    DocumentEditingAccess Current) : EditingRequest;
internal sealed record EndRemainderReplacementFence(Guid Fence, EditingRemainderReplacementOutcome Outcome) : EditingRequest;

public sealed partial class DocumentEditingSession
{
    private Guid? remainderFence;
    private bool remainderSourceStale;

    private async Task<EditingRequestResult> BeginRemainderFenceAsync(BeginRemainderReplacementFence request, CancellationToken token)
    {
        if (remainderFence is not null) return new(EditingRequestOutcome.Busy, Capture());
        if (remainderSourceStale) return new(EditingRequestOutcome.Unavailable, Capture());
        var original = request.Original;
        if (request.Fence == Guid.Empty || original.DraftId != DraftId || original.GraphRevision != graph.Revision ||
            !SameArchiveAccess(access, original.Baseline) || request.Current.Origin != access!.Origin || request.Current.Image != access.Image ||
            request.Current.Properties.ActorId != access.Properties.ActorId || request.Current.Properties.DocumentId != access.Image.DocumentId ||
            sourceAuthority is not ArchivedEditingSourceAuthority authority)
            return new(EditingRequestOutcome.StateChanged, Capture());
        // The remainder review may explicitly accept changed requisites. Validate that exact fresh
        // reviewed access, rather than treating old draft properties as present write authority.
        var current = await authority.RecheckReviewedAsync(request.Current, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (current.Availability != DocumentEditingAvailability.Available)
            return new(EditingRequestOutcome.Unavailable, Capture());
        remainderFence = request.Fence;
        return new(EditingRequestOutcome.Applied, Capture());
    }

    private async Task<EditingRequestResult> EndRemainderFenceAsync(EndRemainderReplacementFence request, CancellationToken token)
    {
        if (remainderFence != request.Fence) return new(EditingRequestOutcome.StateChanged, Capture());
        try
        {
            availability = DocumentEditingAvailability.Conflict;
            remainderSourceStale = request.Outcome != EditingRemainderReplacementOutcome.ProvenNoWrite;
            if (request.Outcome == EditingRemainderReplacementOutcome.ProvenNoWrite)
            {
                try { availability = await sourceAuthority.RecheckAsync(token).ConfigureAwait(false); }
                catch { availability = DocumentEditingAvailability.Conflict; }
            }
            renditionCache.RemoveOwner(renditionOwner);
            try { await InvalidatePreparedOutputAsync().ConfigureAwait(false); } catch { }
            return new(EditingRequestOutcome.Applied, Capture());
        }
        finally { remainderFence = null; }
    }

    // One reservation owns this control request. Waiting for the existing bounded writer prevents a
    // full page-request queue from stranding the fence; no second consumer or detached task is created.
    internal async Task<EditingRequestResult> FinishRemainderFenceAsync(Guid fence, EditingRemainderReplacementOutcome outcome)
    {
        var pending = new Pending(new EndRemainderReplacementFence(fence, outcome), CancellationToken.None, lifetimeToken, operationTimeout);
        try { await queue.Writer.WriteAsync(pending, lifetimeToken).ConfigureAwait(false); }
        catch (Exception error) when (error is ChannelClosedException or OperationCanceledException)
        { pending.Dispose(); return new(EditingRequestOutcome.Closed); }
        return await pending.Completion.Task.ConfigureAwait(false);
    }
}
