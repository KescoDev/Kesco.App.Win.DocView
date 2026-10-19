namespace DocView.Imaging.Contracts;

/// <summary>Filesystem-only immutable stand content publication; no document properties or database identities.</summary>
public sealed record PrivateArchiveCommitRequest(string PrivateRoot, string StandRoot, int ArchiveId, string Action,
    Guid OperationId, Guid StageToken, PrivateSaveArtifactDescriptor Artifact, int Version = 1);
/// <summary>Exact physical content acknowledgement; never a native document save or database receipt.</summary>
public sealed record PrivateArchiveCommitReply(Guid OperationId, bool Sealed = false, bool Removed = false,
    string? Error = null, int Version = 1);

/// <summary>Restricts immutable canonical files to the already marked standalone archive and bounded scalar commands.</summary>
public static class PrivateArchiveCommitProtocol
{
    /// <summary>Small private command bound; content is streamed on disk, never in the command frame.</summary>
    public const int MaximumMessageBytes = PrivateArchiveStageProtocol.MaximumMessageBytes;

    /// <summary>Rejects an invalid root/action/identity before any ownership or filesystem access.</summary>
    public static void Validate(PrivateArchiveCommitRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot);
        _ = PrivateArchiveStageProtocol.ValidateStandRoot(request.StandRoot);
        PrivateSaveArtifactProtocol.ValidateDescriptor(request.Artifact);
        if (request.Version != 1 || request.OperationId == Guid.Empty || request.StageToken == Guid.Empty || request.ArchiveId <= 0 ||
            request.Action is not ("Copy" or "Read" or "Delete")) throw new ArgumentException("Invalid stand canonical command.");
    }

    /// <summary>Resolves one operation-owned immutable file; physical existence alone never grants ownership or completion.</summary>
    public static string Resolve(string root, Guid operationId, PrivateSaveArtifactDescriptor artifact)
    {
        PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (operationId == Guid.Empty) throw new ArgumentException("A canonical operation identity is required.");
        return Path.Combine(PrivateArchiveStageProtocol.ValidateStandRoot(root), "Saved", operationId.ToString("N") + "." + artifact.Format);
    }
}
