using System.Text;

namespace DocView.Imaging.Contracts;

/// <summary>Private whole-catalog observation/CAS command; opaque metadata never becomes an operational diagnostic.</summary>
/// <remarks>The trusted parent owns business mapping. NULL expected digest requires an absent catalog.
/// RequestId correlates one process exchange, not a replay/idempotency key or native save permission.</remarks>
public sealed record PrivateStandCatalogRequest(string Root, string Action, Guid RequestId,
    string? PayloadBase64 = null, string? ExpectedSha256 = null, int Version = 1)
{
    /// <summary>Excludes private root, catalog values and digest from accidental formatting.</summary>
    public override string ToString() => nameof(PrivateStandCatalogRequest);
}

/// <summary>Exact opaque observation or closed acknowledgement; an IO failure cannot imply that the write was rolled back.</summary>
public sealed record PrivateStandCatalogReply(Guid RequestId, string? PayloadBase64 = null, string? Sha256 = null,
    bool Written = false, string? Error = null, int Version = 1)
{
    /// <summary>Excludes catalog values/digest from accidental logging.</summary>
    public override string ToString() => nameof(PrivateStandCatalogReply);
}

/// <summary>Technical bounds and narrow owned scope for B13 standalone metadata, independent of SQL and image codecs.</summary>
public static class PrivateStandCatalogProtocol
{
    /// <summary>Entire private catalog bound; large document bytes never enter this store.</summary>
    public const int MaximumPayloadBytes = 2 * 1024 * 1024;
    /// <summary>Bounded base64 command/reply plus private root and scalar overhead.</summary>
    public const int MaximumMessageBytes = 4 * 1024 * 1024;
    /// <summary>Interrupted temporary files remain evidence, never automatically deleted to make room.</summary>
    public const int MaximumTemporaryFiles = 32;
    /// <summary>Exact root ownership literal, separate from non-PII save journals/artifacts.</summary>
    public const string Marker = "DOCVIEW-SAVE-SIMULATOR-CATALOG-v1";

    /// <summary>Per-user private metadata storage, independent of executable, logs and the shared file archive.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveSimulator");

    /// <summary>Allows only the private default or one exact TEMP fixture; no relative/network/arbitrary application directory.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private simulator catalog scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        string name = Path.GetFileName(full), prefix = "docview-save-simulator-";
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty) return full;
        throw new ArgumentException("Private simulator catalog root is outside its owned scope.");
    }

    /// <summary>Rejects unsupported action/version, malformed payload shape or contradictory observation/write fields.</summary>
    public static void Validate(PrivateStandCatalogRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        if (request.Version != 1 || request.RequestId == Guid.Empty || request.Action is not ("Read" or "Write") ||
            request.Action == "Read" && (request.PayloadBase64 is not null || request.ExpectedSha256 is not null) ||
            request.Action == "Write" && (request.PayloadBase64 is null || !IsDigest(request.ExpectedSha256, allowNull: true)))
            throw new ArgumentException("Invalid private catalog command.");
        if (request.Action == "Write") ValidatePayloadShape(request.PayloadBase64!);
    }

    /// <summary>Decodes one bounded opaque payload; caller owns the returned array, which must not be logged.</summary>
    public static byte[] DecodePayload(string payload)
    {
        ValidatePayloadShape(payload);
        var bytes = Convert.FromBase64String(payload);
        if (bytes.Length is < 1 or > MaximumPayloadBytes) throw new InvalidDataException("Invalid private catalog payload size.");
        return bytes;
    }

    /// <summary>Checks the fixed digest representation; it is concurrency evidence, never a document identifier.</summary>
    public static bool IsDigest(string? value, bool allowNull = false) => value is null ? allowNull : value.Length == 64 && value.All(char.IsAsciiHexDigit);

    /// <summary>Bounds base64 before allocation and refuses whitespace/non-ASCII JSON expansion.</summary>
    private static void ValidatePayloadShape(string payload)
    {
        ArgumentNullException.ThrowIfNull(payload);
        if (payload.Length < 4 || payload.Length > (MaximumPayloadBytes + 2) / 3 * 4 || payload.Length % 4 != 0 ||
            payload.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('+' or '/' or '=')))
            throw new InvalidDataException("Invalid private catalog encoding.");
    }
}
