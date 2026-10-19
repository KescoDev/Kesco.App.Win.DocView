namespace DocView.Imaging.Contracts;

/// <summary>Private metadata-only file operation; domain records remain opaque to the isolated document worker.</summary>
/// <remarks>Only a trusted parent uses framed stdin. Root and JSON never appear in CLI/stdout diagnostics.
/// ExpectedSha256 is conditional filesystem evidence, not server idempotency or content-save authority.</remarks>
public sealed record PrivateJournalRequest(string Root, string Action, Guid OperationId, string? Record = null,
    string? ExpectedSha256 = null, bool Terminal = false, int Maximum = 0, int Version = 1);

/// <summary>Bounded private record/acknowledgement; errors are closed codes without paths, payloads or exception messages.</summary>
public sealed record PrivateJournalReply(Guid OperationId, string? Record = null, PrivateJournalRecord[]? Records = null,
    bool Written = false, string? Error = null, int Version = 1);

/// <summary>Opaque pending record bound to its GUID filename; the parent additionally validates the domain identity.</summary>
public sealed record PrivateJournalRecord(Guid OperationId, string Record);

/// <summary>Technical scope and memory limits shared by the worker and journal transport.</summary>
public static class PrivateJournalProtocol
{
    /// <summary>One scalar JSON phase record, never document bytes.</summary>
    public const int MaximumRecordBytes = 8192;
    /// <summary>One framed command with escaping and trusted root.</summary>
    public const int MaximumRequestBytes = 32768;
    /// <summary>At most256 pending scalar records, including JSON escaping overhead.</summary>
    public const int MaximumReplyBytes = 4 * 1024 * 1024;
    /// <summary>Bounded recovery/storage admission; completed records are kept separately.</summary>
    public const int MaximumPending = 256;
    /// <summary>Literal ownership contract for this isolated metadata store.</summary>
    public const string Marker = "DOCVIEW-SAVE-JOURNAL-v1";

    /// <summary>Default per-user private location, independent of executable/log directories.</summary>
    public static string DefaultRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DocView", "SaveJournal");

    /// <summary>Allows only the per-user default or one unique TEMP fixture; no network/relative/arbitrary application directory.</summary>
    public static string ValidateRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || root.Length > 2048 || !Path.IsPathFullyQualified(root) || root.StartsWith(@"\\", StringComparison.Ordinal))
            throw new ArgumentException("Invalid private journal scope.");
        string full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (string.Equals(full, Path.TrimEndingDirectorySeparator(Path.GetFullPath(DefaultRoot)), comparison)) return full;
        string name = Path.GetFileName(full), prefix = "docview-save-journal-";
        if (string.Equals(Path.GetDirectoryName(full), Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())), comparison) &&
            name.StartsWith(prefix, StringComparison.Ordinal) && Guid.TryParseExact(name[prefix.Length..], "N", out var id) && id != Guid.Empty)
            return full;
        throw new ArgumentException("Private journal root is outside its owned scope.");
    }

    /// <summary>Rejects unknown versions/actions and contradictory payloads before any filesystem mutation.</summary>
    public static void Validate(PrivateJournalRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); _ = ValidateRoot(request.Root);
        bool hash = request.ExpectedSha256 is null || request.ExpectedSha256.Length == 64 && request.ExpectedSha256.All(char.IsAsciiHexDigit);
        bool valid = request.Action switch
        {
            "Read" => request.OperationId != Guid.Empty && request.Record is null && request.ExpectedSha256 is null && !request.Terminal && request.Maximum == 0,
            "Write" => request.OperationId != Guid.Empty && request.Record is not null &&
                System.Text.Encoding.UTF8.GetByteCount(request.Record) is > 0 and <= MaximumRecordBytes && hash && request.Maximum == 0,
            "Pending" => request.OperationId == Guid.Empty && request.Record is null && request.ExpectedSha256 is null &&
                !request.Terminal && request.Maximum is > 0 and <= MaximumPending,
            _ => false
        };
        if (request.Version != 1 || !valid) throw new ArgumentException("Invalid private journal command.");
    }
}
