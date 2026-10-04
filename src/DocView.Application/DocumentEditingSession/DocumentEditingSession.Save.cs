using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Internal transferred-lease receiver; only the B13 preparation owner may implement this ownership boundary.</summary>
/// <remarks>Called on the editing consumer immediately after new native output creation. Retention precedes
/// validation/recheck so cancellation or failure cannot lose the candidate. Borrowed session sources are rejected
/// before this call. The receiver performs only a short ownership registration, no IO or UI callbacks.</remarks>
internal interface IDocumentSaveArtifactReceiver
{
    /// <summary>Retains the newly created lease until a proven abort or confirmed required save completion.</summary>
    void Retain(IEditingArtifactLease lease);
}

/// <summary>Registry-only revision-bound output transfer in the same queue as all editing mutations and closes.</summary>
internal sealed record PrepareEditingSave(DocumentSaveRequest Request, IDocumentSaveArtifactReceiver Receiver) : EditingRequest, IEditingRevisionRequest
{
    /// <summary>Captured graph revision checked by the existing queue before preparation begins.</summary>
    public long ExpectedRevision => ((EditingDocumentSaveSource)Request.Source).GraphRevision;
}

public sealed partial class DocumentEditingSession
{
    /// <summary>Stable identity of this private draft; neither an archive ID, SQL revision nor filesystem token.</summary>
    public Guid DraftId => renditionOwner;

    /// <summary>Prepares an independently owned save artifact while this sole consumer borrows the source graph/leases.</summary>
    /// <remarks>Called only after registry reservation and the ordinary current-authorization recheck.
    /// The recipient immediately owns new output, including failed/cancelled candidates. No session source or
    /// borrowed PreparedOutput is transferred; dirty/history/revision remain untouched. Further edits after
    /// completion cannot mutate the sealed output or authorize checkpointing their newer graph revision.</remarks>
    private async Task<IEditingArtifactLease> PrepareSaveOutputAsync(PrepareEditingSave action, CancellationToken token)
    {
        action.Request.Validate();
        if (action.Request.Source is not EditingDocumentSaveSource source || source.DraftId != DraftId ||
            source.Baseline.Origin != access.Origin || source.Baseline.Image != access.Image ||
            !source.Baseline.Properties.HasSameRevision(access.Properties) || source.GraphRevision != graph.Revision)
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        if (access.Properties.Signatures.IsDefault || access.Properties.Signatures.Any(signature => signature.ImageId == access.Image.ImageId) ||
            provider is not IEditingArtifactOutputPreparer outputs)
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        var captured = DocumentSaveGraphPolicy.Capture(Capture().Graph, action.Request.Selection);
        var expected = captured.Pages.Select(page => EditingOutputGeometryPolicy.For(page, captured.Format)).ToImmutableArray();
        var candidate = await outputs.PrepareNativeOutputAsync(captured, artifacts.Values.ToImmutableArray(), token).ConfigureAwait(false);
        if (candidate is null || artifacts.Values.Any(lease => ReferenceEquals(lease, candidate)) ||
            preparedArtifacts.Any(lease => ReferenceEquals(lease, candidate)))
            throw new InvalidDataException("Save preparation returned no new transferable output.");
        action.Receiver.Retain(candidate); // Ownership survives every later validation/recheck/cancellation failure.
        ValidateArtifact(candidate);
        if (candidate.Bytes > 1024L * 1024 * 1024 || candidate.PreferredOutput != captured.Format ||
            candidate.NativePages.Length != captured.Pages.Length || artifacts.ContainsKey(candidate.Id) ||
            preparedArtifacts.Any(lease => lease.Id == candidate.Id))
            throw new InvalidDataException("Save output differs from its captured editing graph.");
        for (int index = 0; index < expected.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (!EditingOutputGeometry.MatchesPrepared(candidate.NativePages[index], expected[index], captured.Format))
                throw new InvalidDataException("Save output geometry differs from its captured editing graph.");
        }
        var confirmed = await authorization.RecheckAsync(access, token).ConfigureAwait(false); token.ThrowIfCancellationRequested();
        if (confirmed.Availability != DocumentEditingAvailability.Available)
        {
            availability = confirmed.Availability;
            throw new DocumentSaveOperationException(confirmed.Availability == DocumentEditingAvailability.Denied ?
                DocumentSaveIssue.Denied : DocumentSaveIssue.Conflict);
        }
        return candidate;
    }
}
