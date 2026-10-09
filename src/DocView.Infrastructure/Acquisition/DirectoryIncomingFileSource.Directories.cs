using System.Collections.Immutable;
using System.Text.Json;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

public sealed partial class DirectoryIncomingFileSource
{
    /// <inheritdoc />
    public ValueTask<IncomingDirectoryPage> ReadDirectoriesAsync(string? continuation, CancellationToken token) => RunAsync(() =>
    {
        DirectoryCursor? cursor = null;
        if (continuation is not null)
        {
            if (continuation.Length > 4096) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
            try { cursor = JsonSerializer.Deserialize<DirectoryCursor>(continuation); }
            catch (JsonException) { throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
            if (cursor is null || cursor.Source != sourceId || !ValidDirectoryName(cursor.Name)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        }
        var page = new List<string>(101); int examined = 0;
        foreach (var path in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
        {
            token.ThrowIfCancellationRequested();
            if (++examined > 50000) throw new DeliveryRefusalException(DeliveryIssue.Capacity);
            var info = new DirectoryInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0 || !ValidDirectoryName(info.Name)) continue;
            if (cursor is not null && StringComparer.OrdinalIgnoreCase.Compare(info.Name, cursor.Name) <= 0) continue;
            int position = page.BinarySearch(info.Name, StringComparer.OrdinalIgnoreCase);
            page.Insert(position < 0 ? ~position : position, info.Name);
            if (page.Count > 101) page.RemoveAt(101);
        }
        bool more = page.Count > 100;
        if (more) page.RemoveAt(100);
        return new IncomingDirectoryPage(page.Select(name => new IncomingDirectory(name)).ToImmutableArray(),
            more ? JsonSerializer.Serialize(new DirectoryCursor(sourceId, page[^1])) : null);
    }, token);
    internal static bool ValidDirectoryName(string? name) => !string.IsNullOrWhiteSpace(name) && name.Length <= 1024 &&
        name is not "." and not ".." && !name.EndsWith('.') && !name.EndsWith(' ') &&
        !name.Any(char.IsControl) && name.IndexOfAny(['/', '\\', ':', '\0', '<', '>', '"', '|', '?', '*']) < 0;
    private sealed record DirectoryCursor(Guid Source, string Name);
}
