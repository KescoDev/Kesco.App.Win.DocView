namespace DocView.Application;

/// <summary>Exact shared unarchived draft/revision plus its original registered fax, distinct from edited output bytes.</summary>
/// <remarks>Created from an actual acquisition owner snapshot. The registry/session must match all fields
/// again during preparation; this capture grants no source lease, archive identity or dirty checkpoint.</remarks>
public sealed record EditedAcquiredFaxDocumentSaveSource(Guid DraftId, long GraphRevision,
    AcquiredFaxDocumentSaveSource Acquisition) : DocumentSaveSource
{
    /// <summary>Rejects corrupt identity shape before current source authority or any output preparation.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Acquisition); Acquisition.Validate();
        if (DraftId == Guid.Empty || DraftId == Acquisition.SourceId || GraphRevision < 0)
            throw new ArgumentException("Invalid acquisition editing capture.");
    }
    /// <summary>Does not expose acquisition defaults or integrity fingerprints to diagnostics.</summary>
    public override string ToString() => nameof(EditedAcquiredFaxDocumentSaveSource);
}
