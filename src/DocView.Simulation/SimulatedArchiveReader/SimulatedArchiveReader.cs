using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явный архив разработки и тестов; рабочие данные не читает и не заявляет воспроизведение прав БД.</summary>
/// <remarks>Deterministic synthetic rows exercise paging, empty folders, metadata and cancellation using the real browsing port.</remarks>
public sealed partial class SimulatedArchiveReader : IArchiveReader, IMessageReader, IMessageReadStore, IFolderWriter, IFolderCreator, IFolderDeleter, IFolderMover, IDocumentWorkStore, IWorkBatchStore
{
    // Protects synthetic hierarchy/identity across overlapping reads and writes; no production authorization data.
    private readonly object folderLock = new();
    private readonly Dictionary<int, WorkFolder> folders = new()
    { [10] = new(new(1, 10), null, "Договоры", 1), [11] = new(new(1, 11), null, "Пустая папка", 2) };
    private int nextFolderId = 12;
    // Additional memberships share folderLock with hierarchy mutations; archive metadata remains independent of work membership.
    private readonly Dictionary<(int DocumentId, int? FolderId), WorkDocument> addedWork = new();
    private int nextWorkItemId = 251;
    // Base memberships can be removed without losing the synthetic archive or its independent message state.
    private readonly HashSet<(int DocumentId, int? FolderId)> removedWork = [];
    private readonly HashSet<int> readMessages = [];
    // Receipt overrides share folderLock; end-work and explicit/history marks observe the same synthetic state.
    private readonly Dictionary<(int Document, int Message), bool> messageMarks = [];
    private readonly Dictionary<int,List<DocumentMessage>> sentMessages=[];
    /// <summary>Записывает подтверждённую демонстрационную отправку только фактического искусственного отправителя; внешняя доставка получателю не подразумевается.</summary>
    internal void RecordSentMessage(int id,MessageSubmission message)
    {
        lock(folderLock)
        {
            if(!sentMessages.TryGetValue(message.DocumentId,out var list))sentMessages.Add(message.DocumentId,list=[]);
            list.Insert(0,new(id,message.Body,DateTime.Now,1,"Тестовый оператор",string.Join(", ",message.RecipientIds.Select(x=>$"Сотрудник {x}")),true));
            RouteSentFolderRules(message);
        }
    }
    /// <summary>Явная настройка имитатора, отключённая в существующих ручных сценариях интерфейса; тесты автоматического прочтения явно задают положительную задержку.</summary>
    public int ReadDelayMilliseconds { get; set; }
    private static readonly DateTime Epoch = new(2026, 9, 30, 12, 0, 0);
    private static readonly WorkFolderKey Root = new(1);
    private static readonly WorkFolderKey Contracts = new(1, 10);
    private static readonly IReadOnlyList<WorkDocument> Documents = Enumerable.Range(1, 125).Select(i =>
        new WorkDocument(i, 1000 + i, "Договор", $"Тестовый договор {i:000}", $"Т-{i:000}", Epoch.Date.AddDays(-i),
            "Синтетический документ для проверки интерфейса.", Epoch.AddMinutes(-i), i % 3 != 1, null, i % 5 == 0 ? "Б" : "")).ToArray();
    private static readonly WorkDocument Unassigned = new(0, 2001, "Договор", "Тестовый документ вне работы", "Т-2001",
        Epoch.Date, "Синтетический документ для проверки добавления в работу.", null, true, null, "");

    /// <inheritdoc />
    public async Task<DocumentWorkState?> ReadAsync(int documentId, int employeeId, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            var document = Lookup(documentId);
            if (employeeId != 1 || document is null) return null;
            var placements = new List<WorkPlacement>();
            if (documentId != Unassigned.DocumentId)
            {
                if (!removedWork.Contains((documentId,null))) placements.Add(new(document.WorkItemId, Root));
                if (folders.ContainsKey(10) && !removedWork.Contains((documentId,10))) placements.Add(new(document.WorkItemId + 125, Contracts));
            }
            placements.AddRange(addedWork.Where(x => x.Key.DocumentId == documentId).Select(x => new WorkPlacement(x.Value.WorkItemId, new(1, x.Key.FolderId))));
            return new(documentId, document.Title, 1, placements);
        }
    }

    /// <inheritdoc />
    public async Task<WorkPlacementReceipt?> AddAsync(int documentId, WorkFolderKey destination, CancellationToken cancellationToken)
    {
        await Task.Delay(100, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var document = Lookup(documentId);
            if (destination.EmployeeId != 1 || document is null || (destination.FolderId is int id && !folders.ContainsKey(id))) return null;
            var existing = VisibleDocuments(destination).FirstOrDefault(x => x.DocumentId == documentId);
            if (existing is not null) return new(documentId, new(existing.WorkItemId, destination), false);
            var added = document with { WorkItemId = nextWorkItemId++ };
            addedWork.Add((documentId, destination.FolderId), added);
            return new(documentId, new(added.WorkItemId, destination), true);
        }
    }

    private static WorkDocument? Lookup(int documentId) => documentId == Unassigned.DocumentId ? Unassigned : Documents.FirstOrDefault(x => x.DocumentId == documentId);

    /// <summary>Возвращает краткий снимок имитатора под folderLock; базовые архивные строки сохраняются после удаления рабочих принадлежностей папок.</summary>
    private IReadOnlyList<WorkDocument> VisibleDocuments(WorkFolderKey folder)
    {
        if (folder.EmployeeId != 1 || (folder.FolderId is int id && !folders.ContainsKey(id))) return [];
        IEnumerable<WorkDocument> initial = folder == Root ? Documents : folder == Contracts ? Documents.Select(x => x with { WorkItemId = x.WorkItemId + 125 }) : [];
        return addedWork.Where(x => x.Key.FolderId == folder.FolderId).Select(x => x.Value)
            .Concat(initial.Where(x => !removedWork.Contains((x.DocumentId,folder.FolderId))))
            .Select(x => x with { IsRead = IsDocumentRead(x.DocumentId) }).ToArray();
    }

    /// <summary>Читает согласованный искусственный набор под той же блокировкой, что изменения иерархии и принадлежностей; не рабочая проверка доступа.</summary>
    public async Task<WorkBatchSnapshot?> ReadBatchAsync(int employeeId, IReadOnlyList<int> documentIds, CancellationToken token)
    {
        await Task.Delay(80,token).ConfigureAwait(false);
        lock(folderLock)
        {
            if(employeeId!=1 || documentIds.Any(id=>Lookup(id) is null))return null;
            var all=new[]{Root}.Concat(folders.Values.Select(x=>x.Key)).SelectMany(key=>VisibleDocuments(key).Select(doc=>(key,doc)))
                .ToLookup(x=>x.doc.DocumentId);
            return new(documentIds.Select(id=>new DocumentWorkState(id,Lookup(id)!.Title,1,
                all[id].Select(x=>new WorkPlacement(x.doc.WorkItemId,x.key)).ToArray())).ToArray(),
                documentIds.Where(id=>!IsDocumentRead(id)).ToArray());
        }
    }

    /// <summary>Атомарно имитирует явные изменения и завершение работы; архивные метаданные и посторонние принадлежности сохраняются.</summary>
    public async Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request,CancellationToken token)
        => await ApplyCoreAsync(request, null, token).ConfigureAwait(false);

    /// <inheritdoc />
    public Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
        => ApplyCoreAsync(new(changes[0].Folder.EmployeeId, changes.Select(x => x.DocumentId).Distinct().ToArray(), []), changes, token);

    /// <summary>Фиксирует фактические переходы под folderLock, чтобы команды без изменений не отменяли принадлежности другого действия.</summary>
    private async Task<WorkBatchReceipt?> ApplyCoreAsync(WorkBatchRequest request, IReadOnlyList<WorkMembershipChange>? exact, CancellationToken token)
    {
        await Task.Delay(100,token).ConfigureAwait(false);
        lock(folderLock)
        {
            token.ThrowIfCancellationRequested();
            if(request.EmployeeId!=1 || request.DocumentIds.Any(id=>Lookup(id) is null) ||
                request.Changes.Any(c=>c.Folder.EmployeeId!=1 || (c.Folder.FolderId is int id && !folders.ContainsKey(id))) ||
                (exact?.Any(c=>c.Folder.EmployeeId!=1 || (c.Folder.FolderId is int id && !folders.ContainsKey(id))) ?? false))return null;
            int added=0,removed=0,read=0;
            List<WorkMembershipChange> delta = [];
            foreach(int id in request.DocumentIds)
            {
                var changes=exact is not null ? exact.Where(x=>x.DocumentId==id).Select(x=>new WorkFolderChange(x.Folder,x.Present)) :
                    request.EndWork ? new[]{Root}.Concat(folders.Values.Select(x=>x.Key)).Select(x=>new WorkFolderChange(x,false)) : request.Changes;
                foreach(var change in changes)
                {
                    var existing=VisibleDocuments(change.Folder).FirstOrDefault(x=>x.DocumentId==id);
                    if(change.Present && existing is null)
                    { addedWork.Add((id,change.Folder.FolderId),Lookup(id)! with { WorkItemId=nextWorkItemId++ });added++; delta.Add(new(id,change.Folder,true)); }
                    else if(!change.Present && existing is not null)
                    { addedWork.Remove((id,change.Folder.FolderId));removedWork.Add((id,change.Folder.FolderId));removed++; delta.Add(new(id,change.Folder,false)); }
                }
                if(request.EndWork && request.ReadMessages && !IsDocumentRead(id))
                {
                    readMessages.Add(id);
                    foreach(var key in messageMarks.Keys.Where(k=>k.Document==id).ToArray())messageMarks.Remove(key);
                    read++;
                }
            }
            return new(added,removed,read) { Changes = delta.ToArray() };
        }
    }

    /// <inheritdoc />
    public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
            return new([new(1, "Тестовый архив", true)], folders.Values.ToArray())
            { Counters = new[] { Root }.Concat(folders.Values.Select(f => f.Key)).Select(key =>
                { var rows = VisibleDocuments(key); return new FolderCounter(key, rows.Count, rows.Count(d => !d.IsRead)); }).ToArray() };
    }

    /// <summary>Воспроизводимые искусственные сообщения для страниц и отмены с общей рабочей видимостью и прочтением, без моделирования рабочих ролей.</summary>
    public async Task<MessagePage?> ReadAsync(WorkFolderKey folder, int documentId, PageRequest page, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        lock (folderLock)
        {
            var document = VisibleDocuments(folder).FirstOrDefault(d => d.DocumentId == documentId);
            if (document is null) return null;
            var rows = MessageRows(documentId).Skip(page.Offset).Take(page.Size + 1).ToArray();
            return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
        }
    }

    private IEnumerable<DocumentMessage> MessageRows(int documentId) => sentMessages.GetValueOrDefault(documentId,[])
        .Select(m=>messageMarks.TryGetValue((documentId,m.Id),out bool marked)?m with{IsRead=marked}:m)
        .Concat(Enumerable.Range(1, documentId == 1001 ? 125 : 3)
        .Select(i => new DocumentMessage(1000-i, $"Тестовое сообщение {i:000}. Проверьте документ и его реквизиты.", Epoch.AddMinutes(-i),
            2, "Тестовый отправитель", "Тестовый архив", messageMarks.TryGetValue((documentId,1000-i), out bool marked)
                ? marked : readMessages.Contains(documentId) || Lookup(documentId)!.IsRead || i>1)));
    private bool IsDocumentRead(int documentId) => MessageRows(documentId).All(m=>m.IsRead);

    /// <inheritdoc />
    public Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<int>>([1]); }
    /// <inheritdoc />
    public Task<MessageReadOptions> GetOptionsAsync(CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult(new MessageReadOptions(ReadDelayMilliseconds)); }
    /// <summary>Имитирует точные прежние правила диапазона и начального непрочтения только максимума под folderLock.</summary>
    public async Task<MessageReadReceipt?> MarkAsync(int employeeId,int documentId,bool read,CancellationToken token)
    {
        await Task.Delay(80,token).ConfigureAwait(false);
        lock(folderLock)
        {
            token.ThrowIfCancellationRequested();
            if(employeeId!=1 || Lookup(documentId) is null)return null;
            var messages=MessageRows(documentId).Where(m=>!read || !m.IsRead).ToArray();if(messages.Length==0)return null;
            int min=messages.Min(m=>m.Id),max=messages.Max(m=>m.Id);
            MarkRange(documentId,read ? min : max,max,read);return new(1,documentId,min,max,read);
        }
    }
    /// <summary>Повторяет весь зафиксированный диапазон без восстановления прежнего снимка; искусственный архив сохраняется после завершения работы.</summary>
    public async Task<bool> ReplayAsync(MessageReadReceipt receipt,bool read,CancellationToken token)
    {
        await Task.Delay(80,token).ConfigureAwait(false);
        lock(folderLock)
        {
            token.ThrowIfCancellationRequested();
            if(receipt.EmployeeId!=1 || Lookup(receipt.DocumentId) is null || !MessageRows(receipt.DocumentId).Any(m=>m.Id==receipt.MaxMessageId))return false;
            MarkRange(receipt.DocumentId,receipt.MinMessageId,receipt.MaxMessageId,read);return true;
        }
    }
    private void MarkRange(int document,int min,int max,bool read)
    {foreach(var message in MessageRows(document).Where(m=>m.Id>=min && m.Id<=max).ToArray())messageMarks[(document,message.Id)]=read;}

    /// <summary>Имитатор переименования в памяти; проверяет владельца, корень и отсутствие и сбрасывается при перезапуске приложения.</summary>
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

    /// <summary>Создаёт пустого искусственного последнего потомка; разрешает повторные имена и не считает отсутствующего родителя корнем.</summary>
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
                foreach (var ruleId in folderRules.Values.Where(r => r.Destination.FolderId == current).Select(r => r.Id).ToArray()) folderRules.Remove(ruleId);
                if (current == 10) memberships += Documents.Count(x=>!removedWork.Contains((x.DocumentId,10)));
                var extra = addedWork.Keys.Where(x => x.FolderId == current).ToArray();
                foreach (var key in extra) addedWork.Remove(key);
                memberships += extra.Length;
            }
            return new(folder, new(1, target.ParentId), removed, memberships);
        }
    }

    /// <inheritdoc />
    public async Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken cancellationToken)
    {
        await Task.Delay(120, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WorkDocument> visible;
        lock (folderLock) visible = VisibleDocuments(folder);
        return new(SimulatedDocumentOrder.Work(visible,page.Sort).Skip(page.Offset).Take(page.Size).ToArray(), visible.Count > page.Offset + page.Size);
    }

    /// <inheritdoc />
    public async Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int documentId, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        WorkDocument? row;
        lock (folderLock) row = VisibleDocuments(folder).FirstOrDefault(x => x.DocumentId == documentId);
        return row is null ? null : new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
            row.Description, 0, row.MainImageId, Epoch.AddDays(-1), Epoch);
    }
}
