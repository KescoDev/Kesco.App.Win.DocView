using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;

namespace DocView.Domain;

/// <summary>Folder semantics: ordinary file creation UTC differs from scanner metadata/local fallback date.</summary>
public enum IncomingFolderKind
{
    /// <summary>Ordinary local image files use creation UTC and the broader raster format set.</summary>
    SystemFolder,
    /// <summary>Scanner folder uses parsed scan time/local creation fallback and PDF/TIF only.</summary>
    Scanner
}
/// <summary>Identity/version capture; relative name is private display data, never a path authorization.</summary>
public sealed record IncomingFile(Guid SourceId, string RelativeName, long Length, DateTime CreationUtc,
    DateTime LastWriteUtc, DateTime DisplayDate, string Description, string Version)
{
    /// <summary>Excludes private file labels from incidental diagnostics.</summary>
    public override string ToString() => nameof(IncomingFile);
}
/// <summary>Keyset page preserving legacy descending date with a stable name tie-break; no full UI directory buffer.</summary>
public sealed record IncomingFilePage(ImmutableArray<IncomingFile> Items, string? Continuation);
/// <summary>Watcher notification is invalidation only, never evidence that a file is complete.</summary>
public enum IncomingChangeKind
{
    /// <summary>Metadata or content may have changed; probe readiness again.</summary>
    Changed,
    /// <summary>Captured name disappeared.</summary>
    Removed,
    /// <summary>A new name appeared through rename.</summary>
    Renamed,
    /// <summary>Watcher/queue overflow requires a bounded directory reconciliation.</summary>
    RescanRequired
}
/// <summary>One bounded relative-name notification; duplicate events do not initiate imports.</summary>
public sealed record IncomingFileChange(IncomingChangeKind Kind, string? RelativeName);

/// <summary>Source-backed ParseScanInfo filename rules, isolated from filesystem I/O and UI.</summary>
public static class ScanFileMetadata
{
    private static readonly Regex Short = new(@"^_(?<stamp>\d{10})", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex Numeric = new(@"^\d{17}.(tif|pdf)$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    private static readonly Regex Described = new(@"^(?<descr>.+)_(?<stamp>\d{14})\.(tif|pdf)$", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50));
    /// <summary>Returns scan metadata as unspecified local time, or null so the scanner uses CreationTime/name.</summary>
    public static (DateTime Date, string Description)? Parse(string name, int creationUtcYear)
    {
        if (name is null || name.Length > 1024 || creationUtcYear is < 1 or > 9999) return null;
        string? stamp = null; string description = "";
        if (Regex.IsMatch(name, @"^_\d+", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(50)))
        {
            var value = Short.Match(name);
            if (value.Success) stamp = creationUtcYear.ToString("D4", CultureInfo.InvariantCulture) + value.Groups["stamp"].Value;
        }
        else if (name.Length == 21 && Numeric.IsMatch(name)) stamp = name[..14];
        else
        {
            var value = Described.Match(name);
            if (value.Success) { stamp = value.Groups["stamp"].Value; description = value.Groups["descr"].Value; }
        }
        return stamp is not null && DateTime.TryParseExact(stamp, "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var parsed) ? (DateTime.SpecifyKind(parsed, DateTimeKind.Unspecified), description) : null;
    }
    /// <summary>Retains source format sets; scanner accepts PDF/TIF, ordinary folders also TIFF and raster formats.</summary>
    public static bool Supports(string name, IncomingFolderKind kind)
    {
        var extension = Path.GetExtension(name).ToLowerInvariant();
        return kind == IncomingFolderKind.Scanner ? extension is ".pdf" or ".tif" :
            kind == IncomingFolderKind.SystemFolder && extension is ".pdf" or ".bmp" or ".jpg" or ".jpeg" or ".gif" or ".pcx" or ".png" or ".tif" or ".tiff";
    }
}
