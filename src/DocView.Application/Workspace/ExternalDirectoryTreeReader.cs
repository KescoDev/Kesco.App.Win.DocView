using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Complete metadata for one directory; paths remain internal source identities.</summary>
public sealed record ExternalDirectorySnapshot(string Path, ImmutableArray<IncomingFile> Files, ImmutableArray<string> Directories);
/// <summary>Complete is false after any inaccessible subtree; cancellation never returns a successful snapshot.</summary>
public sealed record ExternalDirectoryTreeSnapshot(string Root, ImmutableArray<ExternalDirectorySnapshot> Directories,
    ImmutableArray<string> UnavailableDirectories)
{
    public bool Complete => UnavailableDirectories.IsEmpty;
}

/// <summary>Eager, sequential metadata traversal through existing local/isolated source boundaries. No image decode or retained per-file watchers.</summary>
public sealed class ExternalDirectoryTreeReader(Func<string, IncomingFolderKind, CancellationToken, Task<IIncomingFileSource>> open,
    Action<string,Exception>? reportFailure = null)
{
    public async Task<ExternalDirectoryTreeSnapshot> ReadAsync(string path, IncomingFolderKind kind, CancellationToken token)
    {
        string root = Path.GetFullPath(path);
        var pending = new Queue<string>(); pending.Enqueue(root);
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var directories = ImmutableArray.CreateBuilder<ExternalDirectorySnapshot>();
        var unavailable = ImmutableArray.CreateBuilder<string>();
        while (pending.TryDequeue(out var current))
        {
            token.ThrowIfCancellationRequested();
            if (!visited.Add(current)) continue;
            try
            {
                await using var source = await open(current, kind, token).ConfigureAwait(false);
                if (source is not IIncomingFolderBrowser browser) throw new InvalidDataException("Directory browser unavailable.");
                var files = ImmutableArray.CreateBuilder<IncomingFile>();
                var children = ImmutableArray.CreateBuilder<string>();
                string? continuation = null;
                var cursors = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    var page = await source.ListAsync(continuation, token).ConfigureAwait(false);
                    files.AddRange(page.Items); continuation = page.Continuation;
                    if (continuation is not null && !cursors.Add(continuation)) throw new InvalidDataException("Repeated file cursor.");
                } while (continuation is not null);
                cursors.Clear();
                do
                {
                    var page = await browser.ReadDirectoriesAsync(continuation, token).ConfigureAwait(false);
                    foreach (var child in page.Items)
                    {
                        // Existing providers exclude reparse directories. Also refuse an escaping or malformed provider result.
                        if (string.IsNullOrWhiteSpace(child.Name) || child.Name is "." or ".." || Path.GetFileName(child.Name) != child.Name)
                            throw new InvalidDataException("Invalid immediate directory.");
                        string resolved = Path.GetFullPath(Path.Combine(current, child.Name));
                        if (!resolved.StartsWith(current.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            throw new InvalidDataException("Directory outside parent.");
                        children.Add(resolved);
                    }
                    continuation = page.Continuation;
                    if (continuation is not null && !cursors.Add(continuation)) throw new InvalidDataException("Repeated directory cursor.");
                } while (continuation is not null);
                token.ThrowIfCancellationRequested();
                var discovered = children.Distinct(StringComparer.OrdinalIgnoreCase).ToImmutableArray();
                directories.Add(new(current, files.DistinctBy(file => file.RelativeName, StringComparer.OrdinalIgnoreCase).ToImmutableArray(), discovered));
                foreach (var child in discovered) pending.Enqueue(child);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or DeliveryRefusalException or OperationCanceledException or ArgumentException)
            { unavailable.Add(current); reportFailure?.Invoke(current,error); }
        }
        token.ThrowIfCancellationRequested();
        return new(root, directories.ToImmutable(), unavailable.ToImmutable());
    }
}
