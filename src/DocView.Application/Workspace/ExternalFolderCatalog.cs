using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Exact legacy context values, including the unused Mails and empty None states.</summary>
public enum LegacyWorkspaceContext
{
    /// <summary>No selected source.</summary>
    None = -1,
    /// <summary>Authorized archive tree.</summary>
    Catalog,
    /// <summary>Incoming fax folders.</summary>
    FaxIn,
    /// <summary>Outgoing fax folders.</summary>
    FaxOut,
    /// <summary>Search results.</summary>
    Found,
    /// <summary>Legacy scanner folder (source spelling retained).</summary>
    Scaner,
    /// <summary>User-selected ordinary folder.</summary>
    SystemFolder,
    /// <summary>Own or delegated work.</summary>
    WorkFolder,
    /// <summary>Shared work.</summary>
    SharedWorkFolder,
    /// <summary>Pinned archive document.</summary>
    Document,
    /// <summary>Reserved in the pinned source; has no active folder producer.</summary>
    Mails
}

/// <summary>Visible fax folder facts; path is source data, never an authorization token.</summary>
public sealed record AuthorizedFaxFolder(int Id, FaxDirection Direction, string Caption, string Path)
{
    /// <inheritdoc />
    public override string ToString() => nameof(AuthorizedFaxFolder);
}
/// <summary>Bounded source page, preserving original caption ordering.</summary>
public sealed record AuthorizedFaxFolderPage(ImmutableArray<AuthorizedFaxFolder> Items, bool HasMore);
/// <summary>Authenticated original fax view discovery and exact per-open recheck.</summary>
public interface IAuthorizedFaxFolderReader
{
    /// <summary>Reads one bounded page; no configured single-folder filter.</summary>
    Task<AuthorizedFaxFolderPage> ReadAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token);
    /// <summary>Rechecks exact SID-visible folder and direction before filesystem access.</summary>
    Task<AuthorizedFaxFolder?> FindAsync(int actor, int folder, FaxDirection direction, bool russian, CancellationToken token);
}
/// <summary>Original local-server positional result, with independent scanner and fax roots.</summary>
public sealed record ExternalArchiveServer(int Id, string Name, string ArchivePath, string ScanPath, string FaxPath)
{
    /// <inheritdoc />
    public override string ToString() => nameof(ExternalArchiveServer);
}
/// <summary>One owned, non-replayed original discovery with possible server replication effects.</summary>
public interface IExternalArchiveServerReader
{
    /// <summary>Returns complete original five-column server facts or an explicit failure.</summary>
    Task<IReadOnlyList<ExternalArchiveServer>> ReadAsync(int actor, CancellationToken token);
}
/// <summary>Finite filesystem admission, independently checked from SQL visibility.</summary>
public interface IExternalDirectoryAccess
{
    /// <summary>Checks actual enumeration access under the current Windows identity.</summary>
    Task<bool> CanReadAsync(string path, IncomingFolderKind kind, CancellationToken token);
}
/// <summary>Source-backed legacy FaxPath/ScanPath resolution, without guessed server shares.</summary>
public sealed class ExternalFolderCatalog(IAuthorizedFaxFolderReader folders, IExternalArchiveServerReader servers, IExternalDirectoryAccess files)
{
    /// <summary>Reads the original visible SQL folder page without remote filesystem probing.</summary>
    public Task<AuthorizedFaxFolderPage> ReadFaxAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token)
        => folders.ReadAsync(actor, direction, offset, russian, token);

    /// <summary>Rechecks current facts; path/name changes cannot redirect a captured folder selection.</summary>
    public async Task<string> ResolveFaxAsync(int actor, AuthorizedFaxFolder captured, CancellationToken token)
    {
        var current = await folders.FindAsync(actor, captured.Id, captured.Direction, true, token).ConfigureAwait(false);
        if (current is null) throw new DeliveryRefusalException(DeliveryIssue.Denied);
        if (!string.Equals(current.Path, captured.Path, StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.SourceChanged);
        if (Path.IsPathFullyQualified(current.Path))
        {
            if (await files.CanReadAsync(current.Path, IncomingFolderKind.SystemFolder, token).ConfigureAwait(false)) return Path.GetFullPath(current.Path);
        }
        else
        {
            ValidateRelative(current.Path);
            foreach (var server in await servers.ReadAsync(actor, token).ConfigureAwait(false))
            {
                if (string.IsNullOrWhiteSpace(server.FaxPath) || !Path.IsPathFullyQualified(server.FaxPath)) continue;
                string candidate = WithinRoot(server.FaxPath, current.Path);
                if (await files.CanReadAsync(candidate, IncomingFolderKind.SystemFolder, token).ConfigureAwait(false)) return candidate;
            }
        }
        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    /// <summary>Scanner root follows original server preference; configured override must independently exist.</summary>
    public async Task<IReadOnlyList<string>> ReadScannerRootsAsync(int actor, string? configured, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            return [Path.GetFullPath(configured)];
        }
        var roots = (await servers.ReadAsync(actor, token).ConfigureAwait(false))
            .Where(server => !string.IsNullOrWhiteSpace(server.ScanPath)).Select(server => server.ScanPath!).ToArray();
        if (roots.Length == 0) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        if (roots.Length > 32) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        if (roots.Any(root => !Path.IsPathFullyQualified(root))) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        // Existence is reported by each bounded tree read; do not silently lose inaccessible configured sources.
        return roots.Select(Path.GetFullPath).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Legacy single-root consumer, retained for independently owned acquisition windows.</summary>
    public async Task<string> ResolveScannerAsync(int actor, string? configured, CancellationToken token)
    {
        if (!string.IsNullOrWhiteSpace(configured))
        {
            if (!Path.IsPathFullyQualified(configured)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            if (await files.CanReadAsync(configured, IncomingFolderKind.Scanner, token).ConfigureAwait(false)) return Path.GetFullPath(configured);
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        }
        var first = (await servers.ReadAsync(actor, token).ConfigureAwait(false)).FirstOrDefault(server => !string.IsNullOrWhiteSpace(server.ScanPath));
        if (first is not null && Path.IsPathFullyQualified(first.ScanPath) &&
            await files.CanReadAsync(first.ScanPath, IncomingFolderKind.Scanner, token).ConfigureAwait(false)) return Path.GetFullPath(first.ScanPath);
        throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
    }

    /// <summary>Relative source path stays inside the real configured root; rejects drive/device/traversal escapes.</summary>
    public static string WithinRoot(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root) || string.IsNullOrWhiteSpace(relative) ||
            root.StartsWith("\\\\?", StringComparison.Ordinal) || root.StartsWith("\\\\.", StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        ValidateRelative(relative);
        string parent = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        string child = Path.GetFullPath(Path.Combine(parent, relative));
        if (!child.StartsWith(parent, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        return child;
    }
    private static void ValidateRelative(string relative)
    {
        if (Path.IsPathRooted(relative) || relative.IndexOfAny([':', '\0', '<', '>', '"', '|', '?', '*']) >= 0 ||
            relative.Any(char.IsControl) || relative.Split(['/', '\\']).Any(p => p is ".." or "." or "" || p.EndsWith('.') || p.EndsWith(' ')))
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
    }
}
