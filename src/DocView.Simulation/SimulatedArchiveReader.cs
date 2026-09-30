using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Explicit development/test archive; never reads production data or claims to reproduce database authorization.</summary>
/// <remarks>Deterministic synthetic rows exercise paging, empty folders, metadata and cancellation using the real browsing port.</remarks>
public sealed class SimulatedArchiveReader : IArchiveReader, IFolderWriter, IFolderCreator, IFolderDeleter, IFolderMover
{
    // Protects synthetic hierarchy/identity across overlapping reads and writes; no production authorization data.
    private readonly object folderLock = new();
    private readonly Dictionary<int, WorkFolder> folders = new()
    { [10] = new(new(1, 10), null, "Договоры", 1), [11] = new(new(1, 11), null, "Пустая папка", 2) };
    private int nextFolderId = 12;
    private static readonly DateTime Epoch = new(2026, 9, 30, 12, 0, 0);
    private static readonly WorkFolderKey Root = new(1);
    private static readonly WorkFolderKey Contracts = new(1, 10);
    private static readonly IReadOnlyList<WorkDocument> Documents = Enumerable.Range(1, 125).Select(i =>
        new WorkDocument(i, 1000 + i, "Договор", $"Тестовый договор {i:000}", $"Т-{i:000}", Epoch.Date.AddDays(-i),
            "Синтетический документ для проверки интерфейса.", Epoch.AddMinutes(-i), i % 3 != 1, null, i % 5 == 0 ? "Б" : "")).ToArray();

    /// <inheritdoc />
    public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
            return new([new(1, "Тестовый архив", true)], folders.Values.ToArray());
    }

    /// <summary>In-memory rename simulator; enforces owner/root/missing checks and resets on application restart.</summary>
    public async Task<WorkFolder?> RenameAsync(WorkFolderKey folder, string name, CancellationToken cancellationToken)
    {
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (folder.EmployeeId != 1 || folder.FolderId is not int id || !folders.TryGetValue(id, out var original)) return null;
            return folders[id] = original with { Name = name };
        }
    }

    /// <summary>Creates an empty synthetic last child; permits duplicate names and never reinterprets a missing parent as root.</summary>
    public async Task<WorkFolder?> CreateAsync(WorkFolderKey parent, string name, CancellationToken cancellationToken)
    {
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (parent.EmployeeId != 1 || (parent.FolderId is int id && !folders.ContainsKey(id))) return null;
            int newId = nextFolderId++;
            int order = folders.Values.Where(x => x.ParentId == parent.FolderId).Select(x => x.SortOrder).DefaultIfEmpty(0).Max() + 1;
            return folders[newId] = new(new(1, newId), parent.FolderId, name, order);
        }
    }

    /// <inheritdoc />
    public async Task<WorkFolder?> MoveAsync(FolderMove move, CancellationToken cancellationToken)
    {
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!move.HasValidIdentities || move.Source.EmployeeId != 1 || !folders.TryGetValue(move.Source.FolderId!.Value, out var source)) return null;
            WorkFolder? target = null;
            if (move.Destination.FolderId is int targetId && !folders.TryGetValue(targetId, out target)) return null;
            for (var ancestor = target; ancestor is not null; ancestor = ancestor.ParentId is int id ? folders[id] : null)
                if (ancestor.Key == source.Key) return null;
            int? parent = move.Kind == FolderMoveKind.Before ? target!.ParentId : move.Destination.FolderId;
            if (move.Kind == FolderMoveKind.Into && parent.HasValue && parent == source.ParentId) return source;
            var siblings = folders.Values.Where(x => x.ParentId == parent && x.Key != source.Key).OrderBy(x => x.SortOrder).ToList();
            int position = move.Kind == FolderMoveKind.Before ? siblings.FindIndex(x => x.Key == target!.Key) : siblings.Count;
            siblings.Insert(position, source with { ParentId = parent });
            for (int i = 0; i < siblings.Count; i++) folders[siblings[i].Key.FolderId!.Value] = siblings[i] with { SortOrder = i + 1 };
            return folders[source.Key.FolderId!.Value];
        }
    }

    /// <inheritdoc />
    public async Task<FolderDeletion?> DeleteAsync(WorkFolderKey folder, CancellationToken cancellationToken)
    {
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (folder.EmployeeId != 1 || folder.FolderId is not int id || !folders.TryGetValue(id, out var target)) return null;
            var children = folders.Values.ToLookup(x => x.ParentId);
            var pending = new Stack<int>(); pending.Push(id); int removed = 0, memberships = 0;
            while (pending.TryPop(out int current))
            {
                foreach (var child in children[current]) pending.Push(child.Key.FolderId!.Value);
                folders.Remove(current); removed++;
                if (current == 10) memberships += Documents.Count;
            }
            return new(folder, new(1, target.ParentId), removed, memberships);
        }
    }

    /// <inheritdoc />
    public async Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WorkDocument> visible;
        lock (folderLock) visible = folder == Root || (folder == Contracts && folders.ContainsKey(10)) ? Documents : [];
        return new(visible.Skip(page.Offset).Take(page.Size).ToArray(), visible.Count > page.Offset + page.Size);
    }

    /// <inheritdoc />
    public async Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        WorkDocument? row;
        lock (folderLock) row = (folder == Root || (folder == Contracts && folders.ContainsKey(10)) ? Documents : []).FirstOrDefault(x => x.DocumentId == documentId);
        return row is null ? null : new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
            row.Description, 0, row.MainImageId, Epoch.AddDays(-1), Epoch);
    }
}
