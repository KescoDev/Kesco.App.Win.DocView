namespace DocView.Imaging.Contracts;

/// <summary>Private cleanup target derived from an owned workspace and opaque artifact ID, never an arbitrary file list.</summary>
/// <remarks>The parent generates a unique per-instance workspace and registers ownership before requesting cleanup.
/// Files are addressed by GUID plus the supported extension; the worker never recursively deletes anything.</remarks>
public sealed record PrivateArtifactCleanupRequest(string Workspace, Guid ArtifactId, string Format, int Version = 1);

/// <summary>Cleanup confirmation; absence is an idempotent success, failure retains the parent's ownership.</summary>
public sealed record PrivateArtifactCleanupReply(Guid ArtifactId, bool Removed, string? Error = null, int Version = 1)
{
    /// <summary>Optional failing Windows HRESULT, with no filename or native error message.</summary>
    public int? FileFailureHResult { get; init; }
}

/// <summary>Strict target derivation shared by worker and working-copy adapter.</summary>
public static class PrivateArtifactCleanupProtocol
{
    /// <summary>Returns the single owned file path after validating the protocol/identity/format.</summary>
    public static string Resolve(PrivateArtifactCleanupRequest request)
    {
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.Workspace) || request.Workspace.Length > 2048 ||
            !Path.IsPathFullyQualified(request.Workspace) || request.ArtifactId == Guid.Empty || !NativeSourceFormat.IsSupported(request.Format))
            throw new ArgumentException("Invalid private artifact cleanup target.");
        string root = Path.GetFullPath(request.Workspace), filename = request.ArtifactId.ToString("N") + NativeSourceFormat.Extension(request.Format);
        string target = Path.GetFullPath(Path.Combine(root, filename));
        if (!string.Equals(Path.GetDirectoryName(target), root.TrimEnd(Path.DirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Private artifact escaped its workspace.");
        return target;
    }
}
