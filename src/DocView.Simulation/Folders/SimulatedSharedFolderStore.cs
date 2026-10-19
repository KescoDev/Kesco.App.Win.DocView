using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явный стенд общего доступа с наследуемыми входящими разрешениями, независимой видимостью и командами разрешений фактического владельца.</summary>
/// <remarks>Composition owns this in-memory store and borrows the own archive. Synthetic owner 3 is never a substitution.
/// Membership state publishes atomically; original individual owner grants preserve partial prefixes and audit updates.
/// No database rights or real delivery are claimed.
/// Ordinal text ordering and fixture visibility do not emulate every production collation/permission rule.</remarks>
public sealed class SimulatedSharedFolderStore(IArchiveReader own) : ISharedFolderStore, ISharedGrantStore
{
    // Protects grants, visibility, memberships and revision publication as one stand invariant.
    private readonly object gate = new();
    private readonly Dictionary<int, (int? Parent, string Name, int Order)> incomingFolders = new()
    { [301] = (null, "Документы коллеги", 1), [302] = (301, "Совместная работа", 2), [303] = (302, "Вложенные документы", 3) };
    private readonly Dictionary<int, SharedFolderAccess> incomingGrants = new() { [301] = SharedFolderAccess.ReadOnly, [302] = SharedFolderAccess.FullAccess };
    private readonly Dictionary<(int Folder, int Doc), WorkDocument> memberships = Seed();
    private readonly HashSet<int> hidden = [];
    private readonly Dictionary<int, SharedFolderGrant> directGrants = [];
    private int nextGrantId = 1, nextWorkId = 20001;
    private long revision;
    /// <summary>Управляемая ошибка до выдачи результата для воспроизводимых стендовых проверок отмены и отката.</summary>
    public Action? BeforeCommit { get; set; }
    /// <summary>Ошибка только стенда перед отдельной командой получателя; ранее подтверждённые получатели остаются сохранёнными.</summary>
    public Action<int>? BeforeGrantWrite { get; set; }
    /// <summary>Ошибка потери ответа или отмены только стенда после изменения получателя и до подтверждения.</summary>
    public Action<int>? AfterGrantWrite { get; set; }
    /// <summary>Меняет явное искусственное разрешение предка; null отзывает его, потомки перепроверяют наследование при каждом вызове.</summary>
    public void SetIncomingGrant(int folderId, SharedFolderAccess? access)
    { lock (gate) { if (!incomingFolders.ContainsKey(folderId) || access is { } a && !Enum.IsDefined(a)) throw new ArgumentException("Invalid incoming grant."); if (access is { } value) incomingGrants[folderId] = value; else incomingGrants.Remove(folderId); } }
    /// <summary>Явная потеря разрешения тестовых данных независима от любого разрешения папки.</summary>
    public void SetDocumentVisible(int documentId, bool visible) { lock (gate) { if (visible) hidden.Remove(documentId); else hidden.Add(documentId); } }

    /// <inheritdoc />
    public Task<IReadOnlyList<SharedFolder>> ReadFoldersAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (gate)
        {
            var visible = incomingFolders.Where(x => Access(x.Key) is not null).ToArray(); var ids = visible.Select(x => x.Key).ToHashSet();
            return Task.FromResult<IReadOnlyList<SharedFolder>>(visible.Select(x => new SharedFolder(new(3, x.Key), x.Value.Parent is { } parent && ids.Contains(parent) ? parent : null,
                x.Value.Name, "Тестовый владелец общей папки", x.Value.Order, Access(x.Key)!.Value)).ToArray());
        }
    }
    /// <inheritdoc />
    public Task<DocumentPage?> ReadDocumentsAsync(SharedFolderKey folder, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (gate)
        {
            if (!Available(folder)) return Task.FromResult<DocumentPage?>(null);
            var sorted = SimulatedDocumentOrder.Work(memberships.Where(x => x.Key.Folder == folder.FolderId && !hidden.Contains(x.Key.Doc)).Select(x => x.Value), page.Sort)
                .Skip(page.Offset).Take(page.Size + 1).ToArray();
            return Task.FromResult<DocumentPage?>(new(sorted.Take(page.Size).ToArray(), sorted.Length > page.Size));
        }
    }
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadDocumentAsync(SharedFolderKey folder, int documentId, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (gate)
        {
            if (!Available(folder) || hidden.Contains(documentId) || !memberships.TryGetValue((folder.FolderId, documentId), out var row)) return Task.FromResult<DocumentDetails?>(null);
            return Task.FromResult<DocumentDetails?>(new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate, row.Description, 0, row.MainImageId, new(2026, 10, 2), new(2026, 10, 2)));
        }
    }
    /// <inheritdoc />
    public Task<WorkBatchReceipt?> ChangeMembershipsAsync(SharedFolderKey folder, IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); lock (gate)
        {
            if (!Available(folder) || Access(folder.FolderId) != SharedFolderAccess.FullAccess || changes.Any(x => x.Folder != folder.Membership || hidden.Contains(x.DocumentId) || Document(x.DocumentId, 0) is null)) return Task.FromResult<WorkBatchReceipt?>(null);
            var actual = changes.Where(x => memberships.ContainsKey((folder.FolderId, x.DocumentId)) != x.Present).ToArray();
            BeforeCommit?.Invoke(); token.ThrowIfCancellationRequested();
            foreach (var change in actual) { if (change.Present) memberships.Add((folder.FolderId, change.DocumentId), Document(change.DocumentId, nextWorkId++)!); else memberships.Remove((folder.FolderId, change.DocumentId)); }
            return Task.FromResult<WorkBatchReceipt?>(new(actual.Count(x => x.Present), actual.Count(x => !x.Present), 0) { Changes = Array.AsReadOnly(actual) });
        }
    }
    /// <inheritdoc />
    public async Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder, CancellationToken token)
    {
        if (!await OwnFolderAsync(folder, token).ConfigureAwait(false)) return null;
        lock (gate) return Grants(folder);
    }
    /// <inheritdoc />
    public async Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder, IReadOnlyList<SharedGrantEdit> edits, CancellationToken token)
    {
        if (!await OwnFolderAsync(folder, token).ConfigureAwait(false) || edits.Any(x => x.RecipientId is < 1 or > 3)) return new(SharedGrantOutcome.Unavailable, []);
        lock (gate)
        {
            foreach (var edit in edits)
            {
                var existing = directGrants.Values.SingleOrDefault(x => x.Folder == folder && x.RecipientId == edit.RecipientId);
                if (edit.Original is null && existing is not null) return new(SharedGrantOutcome.Duplicate, []);
                if (edit.Original is not null && existing != edit.Original) return new(SharedGrantOutcome.Stale, []);
            }
            BeforeCommit?.Invoke(); token.ThrowIfCancellationRequested();
            int confirmed = 0; bool dispatched = false;
            try
            {
                foreach (var edit in edits)
                {
                    token.ThrowIfCancellationRequested(); BeforeGrantWrite?.Invoke(edit.RecipientId); dispatched = true;
                    if (edit.Access is null) directGrants.Remove(edit.Original!.Id);
                    else
                    {
                        int id = edit.Original?.Id ?? nextGrantId++;
                        directGrants[id] = new(id, folder, edit.RecipientId, $"Тестовый сотрудник {edit.RecipientId}", edit.Access.Value, 1, new DateTime(2026, 10, 2).AddMilliseconds(++revision * 10));
                    }
                    AfterGrantWrite?.Invoke(edit.RecipientId); confirmed++;
                }
                return new(SharedGrantOutcome.Completed, Grants(folder));
            }
            catch (Exception) when (dispatched) { throw new SharedFolderException("StandGrantSequence", true, confirmed); }
        }
    }
    private async Task<bool> OwnFolderAsync(WorkFolderKey folder, CancellationToken token)
    { var workspace = await own.GetWorkspaceAsync(token).ConfigureAwait(false); return folder.EmployeeId == 1 && folder.FolderId is not null && workspace.Employees.Any(x => x.Id == 1 && x.CanManageFolders) && workspace.Folders.Any(x => x.Key == folder); }
    private SharedFolderGrant[] Grants(WorkFolderKey folder) => directGrants.Values.Where(x => x.Folder == folder).OrderBy(x => x.RecipientName, StringComparer.Ordinal).ThenBy(x => x.Id).ToArray();
    private bool Available(SharedFolderKey folder) => folder.OwnerId == 3 && incomingFolders.ContainsKey(folder.FolderId) && Access(folder.FolderId) is not null;
    private SharedFolderAccess? Access(int folderId)
    {
        SharedFolderAccess? result = null; var seen = new HashSet<int>(); int? current = folderId;
        while (current is { } id && seen.Add(id) && incomingFolders.TryGetValue(id, out var row))
        { if (incomingGrants.TryGetValue(id, out var access) && (result is null || access > result)) result = access; current = row.Parent; }
        return result;
    }
    private static WorkDocument? Document(int id, int workId)
    { int i = id - 1000; if (i is < 1 or > 125 && id != 2001) return null; return new(workId, id, "Договор", id == 2001 ? "Тестовый документ вне работы" : $"Тестовый договор {i:000}", id == 2001 ? "Т-2001" : $"Т-{i:000}", new DateTime(2026, 9, 30).AddDays(-Math.Max(0, i)), "Общая синтетическая папка.", new DateTime(2026, 10, 2).AddMinutes(-Math.Max(0, i)), true, null, ""); }
    private static Dictionary<(int Folder, int Doc), WorkDocument> Seed()
    {
        var result = new Dictionary<(int, int), WorkDocument>();
        for (int i = 1; i <= 125; i++) result.Add((301, 1000 + i), Document(1000 + i, 10000 + i)!);
        for (int i = 1; i <= 3; i++) result.Add((302, 1000 + i), Document(1000 + i, 11000 + i)!);
        return result;
    }
}
