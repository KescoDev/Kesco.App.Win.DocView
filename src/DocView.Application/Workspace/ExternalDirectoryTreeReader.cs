using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Полные метаданные каталога; пути остаются внутренними идентификаторами источника.</summary>
public sealed record ExternalDirectorySnapshot(string Path, ImmutableArray<IncomingFile> Files, ImmutableArray<string> Directories)
{
    /// <summary>Обход только дерева не должен стирать файлы, уже прочитанные для выбранной папки.</summary>
    public bool FilesLoaded { get; init; } = true;
}
/// <summary>Complete равен false после любого недоступного поддерева; отмена не возвращает успешный снимок.</summary>
public sealed record ExternalDirectoryTreeSnapshot(string Root, ImmutableArray<ExternalDirectorySnapshot> Directories,
    ImmutableArray<string> UnavailableDirectories)
{
    public bool Complete => UnavailableDirectories.IsEmpty;
}

/// <summary>Немедленный последовательный обход метаданных через существующие локальные и изолированные границы источника. Без декодирования изображений и удержания наблюдателей каждого файла.</summary>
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
            if (visited.Count >= 10000)
            {
                unavailable.Add(current); unavailable.AddRange(pending);
                reportFailure?.Invoke(current, new InvalidDataException("Directory traversal limit exceeded."));
                break;
            }
            if (!visited.Add(current)) continue;
            try
            {
                await using var source = await open(current, kind, token).ConfigureAwait(false);
                if (source is not IIncomingFolderBrowser browser) throw new InvalidDataException("Directory browser unavailable.");
                var children = ImmutableArray.CreateBuilder<string>();
                string? continuation = null;
                var cursors = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    var page = await browser.ReadDirectoriesAsync(continuation, token).ConfigureAwait(false);
                    foreach (var child in page.Items)
                    {
                        // Существующие поставщики исключают каталоги с точками повторного анализа. Также отклоняем выходящий за границы или неверный результат поставщика.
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
                directories.Add(new(current, [], discovered) { FilesLoaded = false });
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
