using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Явно подключаемый адаптер стенда с независимыми собственными и замещаемыми размещениями одного искусственного архива.</summary>
/// <remarks>Used by --demo-substitution and MVVM tests. The owner handles folder administration;
/// employee 2 only has work permissions. Each underlying simulator owns its bounded in-memory state.
/// Revocation is explicit, without polling/timers. SQL date, audit and locking semantics require integration tests.</remarks>
public sealed partial class SimulatedSubstitutionArchive(SimulatedArchiveReader owner) : IArchiveReader, IMessageReader, IMessageReadStore, IDocumentWorkStore, IWorkBatchStore
{
    private readonly SimulatedArchiveReader substitute = new();
    private volatile bool granted = true;
    /// <summary>Явное тестовое событие аннулирует последующие чтения и записи; уже принятый вызов имитатора может завершиться.</summary>
    public bool Granted { get => granted; set => granted = value; }
    private SimulatedArchiveReader? Store(int employee) => employee == 1 ? owner : employee == 2 && Granted ? substitute : null;
    private static WorkFolderKey Local(WorkFolderKey key) => new(1, key.EmployeeId != 2 || key.FolderId is null
        ? key.FolderId : key.FolderId > 1000 ? key.FolderId - 1000 : int.MaxValue);
    private static WorkFolderKey External(WorkFolderKey key) => new(2, key.FolderId + 1000);
    private static DocumentWorkState? External(DocumentWorkState? state) => state is null ? null : state with
    { EmployeeId = 2, Placements = state.Placements.Select(p => new WorkPlacement(p.WorkItemId + 100000, External(p.Folder))).ToArray() };

    /// <inheritdoc />
    public async Task<ArchiveWorkspace> GetWorkspaceAsync(CancellationToken token)
    {
        var own = await owner.GetWorkspaceAsync(token).ConfigureAwait(false);
        if (!Granted) return own;
        var other = await substitute.GetWorkspaceAsync(token).ConfigureAwait(false);
        return new(own.Employees.Concat([new ArchiveEmployee(2, "Замещаемый сотрудник", false)]).ToArray(),
            own.Folders.Concat(other.Folders.Select(f => new WorkFolder(External(f.Key), f.ParentId + 1000, f.Name, f.SortOrder))).ToArray())
        { Counters = own.Counters.Concat(other.Counters.Select(c => c with { Key = External(c.Key) })).ToArray() };
    }
    /// <summary>Направляет искусственные сообщения через то же явное разрешение замещения, что рабочая навигация.</summary>
    public async Task<MessagePage?> ReadAsync(WorkFolderKey folder, int id, PageRequest page, CancellationToken token) =>
        Store(folder.EmployeeId) is { } store ? await store.ReadAsync(Local(folder), id, page, token).ConfigureAwait(false) : null;
    /// <inheritdoc />
    public Task<IReadOnlyList<int>> GetEmployeesAsync(CancellationToken token)
    { token.ThrowIfCancellationRequested(); return Task.FromResult<IReadOnlyList<int>>(Granted ? [1, 2] : [1]); }
    /// <inheritdoc />
    public Task<MessageReadOptions> GetOptionsAsync(CancellationToken token) => owner.GetOptionsAsync(token);
    /// <inheritdoc />
    public async Task<MessageReadReceipt?> MarkAsync(int employeeId, int documentId, bool read, CancellationToken token)
    {
        if (Store(employeeId) is not { } store) return null;
        var result = await store.MarkAsync(1, documentId, read, token).ConfigureAwait(false);
        return result is null ? null : result with { EmployeeId = employeeId };
    }
    /// <inheritdoc />
    public async Task<bool> ReplayAsync(MessageReadReceipt receipt, bool read, CancellationToken token) =>
        Store(receipt.EmployeeId) is { } store && await store.ReplayAsync(receipt with { EmployeeId = 1 }, read, token).ConfigureAwait(false);
    /// <inheritdoc />
    public async Task<DocumentPage> GetDocumentsAsync(WorkFolderKey folder, PageRequest page, CancellationToken token)
    {
        if (Store(folder.EmployeeId) is not { } store) return new([], false);
        var result = await store.GetDocumentsAsync(Local(folder), page, token).ConfigureAwait(false);
        return folder.EmployeeId == 1 ? result : new(result.Items.Select(d => d with { WorkItemId = d.WorkItemId + 100000 }).ToArray(), result.HasMore);
    }
    /// <inheritdoc />
    public async Task<DocumentDetails?> GetDocumentAsync(WorkFolderKey folder, int id, CancellationToken token) =>
        Store(folder.EmployeeId) is { } store ? await store.GetDocumentAsync(Local(folder), id, token).ConfigureAwait(false) : null;
    /// <inheritdoc />
    public async Task<DocumentWorkState?> ReadAsync(int id, int employee, CancellationToken token)
    {
        if (Store(employee) is not { } store) return null;
        var state = await store.ReadAsync(id, 1, token).ConfigureAwait(false);
        return employee == 1 ? state : External(state);
    }
    /// <inheritdoc />
    public async Task<WorkPlacementReceipt?> AddAsync(int id, WorkFolderKey destination, CancellationToken token)
    {
        if (Store(destination.EmployeeId) is not { } store) return null;
        var receipt = await store.AddAsync(id, Local(destination), token).ConfigureAwait(false);
        return destination.EmployeeId == 1 || receipt is null ? receipt :
            new(id, new(receipt.Placement.WorkItemId + 100000, destination), receipt.Created);
    }
    /// <inheritdoc />
    public async Task<WorkBatchSnapshot?> ReadBatchAsync(int employee, IReadOnlyList<int> ids, CancellationToken token)
    {
        if (Store(employee) is not { } store) return null;
        var snapshot = await store.ReadBatchAsync(1, ids, token).ConfigureAwait(false);
        return employee == 1 || snapshot is null ? snapshot : new(snapshot.Documents.Select(s => External(s)!).ToArray(), snapshot.UnreadDocumentIds);
    }
    /// <inheritdoc />
    public async Task<WorkBatchReceipt?> ApplyBatchAsync(WorkBatchRequest request, CancellationToken token)
    {
        var result = Store(request.EmployeeId) is { } store ? await store.ApplyBatchAsync(request with
        { EmployeeId = 1, Changes = request.Changes.Select(c => new WorkFolderChange(Local(c.Folder), c.Present)).ToArray() }, token).ConfigureAwait(false) : null;
        return ExternalReceipt(result, request.EmployeeId);
    }
    /// <inheritdoc />
    public async Task<WorkBatchReceipt?> ReplayBatchAsync(IReadOnlyList<WorkMembershipChange> changes, CancellationToken token)
    {
        int employee = changes[0].Folder.EmployeeId;
        var result = Store(employee) is { } store ? await store.ReplayBatchAsync(changes.Select(c => c with { Folder = Local(c.Folder) }).ToArray(), token).ConfigureAwait(false) : null;
        return ExternalReceipt(result, employee);
    }
    private static WorkBatchReceipt? ExternalReceipt(WorkBatchReceipt? receipt, int employee) => employee == 1 || receipt is null ? receipt :
        receipt with { Changes = receipt.Changes.Select(c => c with { Folder = External(c.Folder) }).ToArray() };
}
