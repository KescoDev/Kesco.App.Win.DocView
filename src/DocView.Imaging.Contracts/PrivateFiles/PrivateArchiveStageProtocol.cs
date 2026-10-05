namespace DocView.Imaging.Contracts;

/// <summary>One filesystem-only stand stage operation; archive identity is a scope label, never SQL authority.</summary>
/// <remarks>Trusted Infrastructure alone supplies roots over private stdin. The worker handles opaque native
/// files without document properties, SQL execution, source checkpoints or server completion claims.</remarks>
public sealed record PrivateArchiveStageRequest(string PrivateRoot, string StandRoot, int ArchiveId, string Action,
    Guid OperationId, PrivateSaveArtifactDescriptor? Artifact = null, int Version = 1);

/// <summary>Closed acknowledgement after independent physical verification and a durable ownership record.</summary>
public sealed record PrivateArchiveStageReply(Guid OperationId, Guid StageToken, bool Sealed = false,
    bool Removed = false, string? Error = null, int Version = 1);

/// <summary>Restricts simulated archive IO to named stand locations and bounded opaque ownership evidence.</summary>
public static class PrivateArchiveStageProtocol
{
    /// <summary>Existing administrator-created SMB stand; the application never creates or changes this share.</summary>
    public const string StandUncRoot = @"\\localhost\DocViewMigration_SaveSim";
    /// <summary>Exact physical alternative for that same dedicated stand, never the imported fixture archive.</summary>
    public const string StandLocalRoot = @"C:\docView_migration\TestArchive\SmbSaveSimulator";
    /// <summary>Marker checked on both the existing share and its physical alternative.</summary>
    public const string SmbMarker = "DOCVIEW-SMB-SAVE-SIM-v1";
    /// <summary>Separate ownership marker for uniquely scoped TEMP archive fixtures.</summary>
    public const string FixtureMarker = "DOCVIEW-SAVE-STAND-v1";
    /// <summary>Uses the same bounded scalar frame size as private artifact ownership commands.</summary>
    public const int MaximumMessageBytes = PrivateSaveArtifactProtocol.MaximumMessageBytes;

    /// <summary>Canonicalizes only allowed test archives, rejecting arbitrary UNC shares and native archive roots.</summary>
    public static string ValidateStandRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root))
            throw new ArgumentException("Invalid stand archive scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (OperatingSystem.IsWindows() && (string.Equals(full, StandUncRoot, comparison) || string.Equals(full, StandLocalRoot, comparison)))
            return full;
        const string prefix = "docview-save-archive-";
        string name = Path.GetFileName(full);
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Archive is outside the dedicated stand scope.");
    }

    /// <summary>Identifies only the already provisioned SMB stand; TEMP fixtures have their own adoption rules.</summary>
    public static bool IsSmbStand(string validatedRoot) => OperatingSystem.IsWindows() &&
        (string.Equals(validatedRoot, StandUncRoot, StringComparison.OrdinalIgnoreCase) ||
         string.Equals(validatedRoot, StandLocalRoot, StringComparison.OrdinalIgnoreCase));

    /// <summary>Rejects malformed identities and actions before any marker, directory or ownership IO.</summary>
    public static void Validate(PrivateArchiveStageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        _ = PrivateSaveArtifactProtocol.ValidateRoot(request.PrivateRoot); _ = ValidateStandRoot(request.StandRoot);
        if (request.Artifact is { } artifact) PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (request.Version != 1 || request.OperationId == Guid.Empty || request.ArchiveId <= 0 ||
            request.Action is not ("Copy" or "Read" or "Delete") || request.Action != "Delete" && request.Artifact is null)
            throw new ArgumentException("Invalid stand staging command.");
    }

    /// <summary>Derives the source-compatible Temp basename from a persisted stage identity, never user text.</summary>
    public static string Basename(Guid stageToken, PrivateSaveArtifactDescriptor artifact)
    {
        PrivateSaveArtifactProtocol.ValidateDescriptor(artifact);
        if (stageToken == Guid.Empty) throw new ArgumentException("An owned stage token is required.");
        return "~" + stageToken.ToString("D") + "." + artifact.Format;
    }

    /// <summary>Resolves only one GUID-addressed stand Temp target; callers still require validated ownership.</summary>
    public static string Resolve(string root, Guid stageToken, PrivateSaveArtifactDescriptor artifact) =>
        Path.Combine(ValidateStandRoot(root), "Temp", Basename(stageToken, artifact));
}
