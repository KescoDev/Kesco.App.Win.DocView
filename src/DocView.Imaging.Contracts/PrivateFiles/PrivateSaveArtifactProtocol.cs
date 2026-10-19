namespace DocView.Imaging.Contracts;

/// <summary>Private immutable artifact evidence retained without document properties, user paths or replayable requests.</summary>
public sealed record PrivateSaveArtifactDescriptor(Guid ArtifactId, string Format, int Pages, long Bytes, string Sha256);

/// <summary>One owned copy/read/delete command; only trusted Infrastructure resolves the temporary source workspace.</summary>
/// <remarks>Copy never mutates or deletes source. Root/Workspace/fingerprint are private stdio data, never CLI/log fields.
/// This is filesystem durability, not a SQL/native save receipt or authority to reset a document's dirty state.</remarks>
public sealed record PrivateSaveArtifactRequest(string Root, string Action, Guid OperationId,
    PrivateSaveArtifactDescriptor? Artifact = null, string? SourceWorkspace = null, int Version = 1);

/// <summary>Closed acknowledgement after physical validation; errors expose no paths, content or exception messages.</summary>
public sealed record PrivateSaveArtifactReply(Guid OperationId, Guid ArtifactId, bool Sealed = false,
    bool Removed = false, string? Error = null, int Version = 1);

/// <summary>Scope, identity and byte bounds for private save artifacts shared by parent and isolated filesystem host.</summary>
public static class PrivateSaveArtifactProtocol
{
    /// <summary>Bounded scalar ownership record, never document bytes or imaging metadata batches.</summary>
    public const int MaximumRecordBytes = 8192;
    /// <summary>Private command/acknowledgement framing limit.</summary>
    public const int MaximumMessageBytes = 16384;
    /// <summary>Maximum unresolved operation records, including interrupted copies.</summary>
    public const int MaximumOperations = 256;
    /// <summary>Reserved disk budget across persisted descriptors, including copies interrupted before sealing.</summary>
    public const long MaximumRetainedBytes = 4L * 1024 * 1024 * 1024;
    /// <summary>One compressed file bound; streaming does not allocate this many bytes.</summary>
    public const long MaximumArtifactBytes = 1024L * 1024 * 1024;
    /// <summary>Literal ownership marker for this private store.</summary>
    public const string Marker = "DOCVIEW-SAVE-ARTIFACTS-v1";
    /// <summary>Per-user location independent of temporary editing workspaces and executable/log directories.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveArtifacts");

    /// <summary>Limits copy/delete authority to the default store or one uniquely named TEMP fixture.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private artifact scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        const string prefix = "docview-save-artifacts-";
        string name = Path.GetFileName(full);
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Private artifact store is outside its owned scope.");
    }

    /// <summary>Validates native immutable scalar evidence without decoding or trusting a filename suffix.</summary>
    public static void ValidateDescriptor(PrivateSaveArtifactDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.ArtifactId == Guid.Empty || descriptor.Format is not ("PDF" or "TIF") ||
            descriptor.Pages is < 1 or > SourcePreparationProtocol.MaximumPages || descriptor.Bytes is <= 0 or > MaximumArtifactBytes ||
            descriptor.Sha256 is null || descriptor.Sha256.Length != 64 || descriptor.Sha256.Any(value => !char.IsAsciiHexDigit(value)))
            throw new ArgumentException("Invalid private save artifact evidence.");
    }

    /// <summary>Rejects contradictory versions/actions/source identities before any filesystem work.</summary>
    public static void Validate(PrivateSaveArtifactRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        if (request.Artifact is { } artifact) ValidateDescriptor(artifact);
        bool valid = request.Action switch
        {
            "Copy" => request.Artifact is not null && request.SourceWorkspace is { Length: > 0 and <= 2048 } &&
                Path.IsPathFullyQualified(request.SourceWorkspace),
            "Read" => request.Artifact is not null && request.SourceWorkspace is null,
            "Delete" => request.SourceWorkspace is null,
            _ => false
        };
        if (request.Version != 1 || request.OperationId == Guid.Empty || !valid) throw new ArgumentException("Invalid private artifact command.");
    }

    /// <summary>Derives only this operation's private file; no caller-provided basename or recursive path is accepted.</summary>
    public static string Resolve(string root, Guid operationId, PrivateSaveArtifactDescriptor artifact)
    {
        string full = ValidateRoot(root); ValidateDescriptor(artifact);
        if (operationId == Guid.Empty) throw new ArgumentException("An owned operation is required.");
        return Path.Combine(full, "Files", operationId.ToString("N") + "." + artifact.ArtifactId.ToString("N") + "." + artifact.Format);
    }
}
