namespace DocView.Imaging.Contracts;

/// <summary>Independent native reopen of exact operation-owned canonical content; it grants no document identity or business rights.</summary>
/// <remarks>Request uses PrivateArchiveCommitRequest with Action Read. Parent verifies exact version/operation,
/// all scalar stage facts, private digest and actual zero exit. No raster/document bytes cross this reply.</remarks>
public sealed record PrivateArchiveProbeReply(Guid OperationId, StoredDocumentInspection? Inspection = null,
    string? Error = null, int Version = 1)
{
    /// <summary>Excludes private integrity evidence from accidental formatting.</summary>
    public override string ToString() => nameof(PrivateArchiveProbeReply);
}
