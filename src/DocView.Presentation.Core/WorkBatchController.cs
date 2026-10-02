using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Tri-state placement intent: null preserves a mixed group; true/false explicitly adds/removes all selected documents.</summary>
public sealed class WorkFolderChoice(WorkFolderKey key, string caption, bool? initial) : INotifyPropertyChanged
{
    private bool? present = initial;
    /// <summary>Captured authorized employee destination, including the null root.</summary>
    public WorkFolderKey Key { get; } = key;
    /// <summary>Full path for the virtualized WPF folder list.</summary>
    public string Caption { get; } = caption;
    /// <summary>Original membership state used to emit only changed intent.</summary>
    public bool? Initial { get; } = initial;
    /// <summary>Editable intent; returning to null leaves mixed membership untouched.</summary>
    public bool? Present { get => present; set { if (present == value) return; present = value; PropertyChanged?.Invoke(this, new(nameof(Present))); } }
    /// <summary>Stable UI Automation identity.</summary>
    public string AutomationId => $"WorkChoice.{Key.EmployeeId}.{Key.FolderId ?? 0}";
    /// <summary>Notifies bindings, without scheduling database work while a checkbox changes.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Event-driven MVVM controller for captured multi-selection placement edits or end-work confirmation.</summary>
/// <remarks>One bounded Channel (capacity 1), one owning consumer on the presentation context; no timers/polling.
/// UI producers enqueue explicit actions. Duplicate actions share the active task; no unbounded backlog.
/// Shutdown cancels I/O, completes the writer and drains every accepted command before releasing resources.
/// Errors are observed inline; uncertain writes require explicit read before another attempt. Owns one folder-name editor.</remarks>
public sealed class WorkBatchController : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly WorkBatchService service;
    private readonly ArchiveBrowser browser;
    private readonly FolderCreator creator;
    private readonly WorkHistoryController? history;

    private readonly int[] ids;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task consumer;
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Captures employee, documents and mode once; main-window navigation cannot redirect the operation.</summary>
    public WorkBatchController(int employeeId, IReadOnlyList<int> documentIds, bool endWork, WorkBatchService service, ArchiveBrowser browser, FolderCreator creator, WorkHistoryController? history = null)
    { EmployeeId = employeeId; ids = documentIds.ToArray(); EndWork = endWork; this.service = service; this.browser = browser; this.creator = creator; this.history = history; consumer = ConsumeAsync(); }
    /// <summary>Captured authorized work employee; provider rechecks this identity.</summary>
    public int EmployeeId { get; }
    /// <summary>Folder administration remains own-only even when work is authorized by substitution.</summary>
    public bool CanManageFolders { get; private set; }
    /// <summary>End-work uses explicit confirmation and removes every placement of the captured employee.</summary>
    public bool EndWork { get; }
    /// <summary>Explicit user choice; remains false unless the user chooses message reading.</summary>
    public bool ReadMessages { get; set; }
    /// <summary>Current authorized selection; cleared before refresh and on read failure.</summary>
    public WorkBatchSnapshot? Snapshot { get; private set; }
    /// <summary>Folder states from one workspace/snapshot, not a query for every folder.</summary>
    public IReadOnlyList<WorkFolderChoice> Folders { get; private set; } = [];
    /// <summary>Human-readable captured document list; displayed in a virtualized list.</summary>
    public IReadOnlyList<string> Documents => Snapshot?.Documents.Select(x => $"{x.DocumentId}: {x.Title}").ToArray() ?? [];
    /// <summary>One accepted operation owns the queue and UI busy state.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Safe outcome without raw driver error or message content.</summary>
    public string Status { get; private set; } = "Загрузка…";
    /// <summary>Sticky reconciliation requirement for the main list after membership/folder writes.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Blocks retries after possibly committed writes until a successful explicit read.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Confirmed counts survive cancellation of later presentation work.</summary>
    public WorkBatchReceipt? Receipt { get; private set; }
    /// <summary>Owned child editor for creating a destination without changing captured documents.</summary>
    public IFolderNameEditor? FolderEditor { get; private set; }
    /// <summary>Only loaded, reconciled state can be confirmed; end-work needs at least one placement.</summary>
    public bool CanApply => !disposed && !IsBusy && FolderEditor is null && !RequiresRefresh && Receipt is null && Snapshot is not null &&
        (!EndWork || Snapshot.Documents.Any(x => x.Placements.Count > 0));
    /// <summary>State changes are raised on the caller's presentation context.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Explicit refresh abandons staged checkbox changes and reconciles an uncertain write, without retrying it.</summary>
    public Task LoadAsync() => Enqueue(async () =>
    {
        Snapshot = null; Folders = []; Receipt = null; CanManageFolders = false;
        var workspace = await browser.LoadWorkspaceAsync(lifetime.Token);
        var snapshot = await service.ReadAsync(EmployeeId, ids, lifetime.Token);
        if (snapshot is null || !workspace.Employees.Any(x => x.Id == EmployeeId))
        { Status = "Один из документов недоступен. Закройте окно и обновите список."; return; }
        CanManageFolders = workspace.Employees.Single(x => x.Id == EmployeeId).CanManageFolders;
        Snapshot = snapshot; BuildFolders(workspace, snapshot); RequiresRefresh = false;
        Status = EndWork ? $"Завершить работу с документами: {ids.Length}? Архивные документы сохранятся. Непрочитанных: {snapshot.UnreadDocumentIds.Count}."
            : "Отметьте нужные папки. Неопределённая отметка сохраняет частичное расположение.";
    });
    /// <summary>Captures checkbox intent before enqueueing; opening/cancelling the window never calls this method.</summary>
    public Task ApplyAsync()
    {
        if (IsBusy) return active;
        if (!CanApply) return Task.CompletedTask;
        var changes = EndWork ? [] : Folders.Where(x => x.Present.HasValue && x.Present != x.Initial).Select(x => new WorkFolderChange(x.Key, x.Present!.Value)).ToArray();
        var request = new WorkBatchRequest(EmployeeId, ids, changes, EndWork, EndWork && ReadMessages);
        return Enqueue(async () =>
        {
            RequiresRefresh = true; RequiresOwnerRefresh = true;
            Receipt = await service.ApplyAsync(request, lifetime.Token);
            if (Receipt is not null) history?.RecordBatch(Receipt);
            Status = Receipt is null ? "Документ или папка недоступны. Обновите данные перед повторной попыткой."
                : $"Готово. Добавлено: {Receipt.Added}; удалено из работы: {Receipt.Removed}; прочитано документов: {Receipt.ReadDocuments}.";
        });
    }
    /// <summary>Reuses B03.01 with a captured parent; one child editor excludes queue actions until it closes.</summary>
    public IFolderNameEditor BeginCreateFolder(WorkFolderKey parent)
    {
        if (!CanCreateFolderAt(parent)) throw new InvalidOperationException("Folder creation unavailable.");
        FolderEditor = new FolderCreateViewModel(new(parent, "", [], true), creator); Changed(); return FolderEditor;
    }
    /// <summary>Portable destination capability shared by Views and the actual begin operation; substitutes cannot create folders.</summary>
    public bool CanCreateFolderAt(WorkFolderKey? parent) => parent is { } key && CanManageFolders && CanApply && !EndWork && Folders.Any(x => x.Key == key);
    /// <summary>Reloads destinations after child close while preserving staged explicit changes in existing folders.</summary>
    public async Task CompleteCreateFolderAsync(IFolderNameEditor editor)
    {
        if (!ReferenceEquals(editor, FolderEditor)) return;
        await editor.DisposeAsync(); FolderEditor = null; RequiresOwnerRefresh |= editor.SavedFolder is not null || editor.RequiresRefresh;
        if (disposed) return;
        var pending = Folders.ToDictionary(x => x.Key, x => x.Present);
        await Enqueue(async () =>
        {
            RequiresRefresh = true;
            var workspace = await browser.LoadWorkspaceAsync(lifetime.Token);
            if (Snapshot is not null) BuildFolders(workspace, Snapshot);
            foreach (var folder in Folders) if (pending.TryGetValue(folder.Key, out var state)) folder.Present = state;
            RequiresRefresh = false;
        });
    }
    /// <summary>Computes membership counts once, then iteratively constructs paths; avoids per-folder database calls and quadratic scans.</summary>
    private void BuildFolders(ArchiveWorkspace workspace, WorkBatchSnapshot snapshot)
    {
        var counts = snapshot.Documents.SelectMany(x => x.Placements).GroupBy(x => x.Folder).ToDictionary(x => x.Key, x => x.Count());
        var children = workspace.Folders.Where(x => x.Key.EmployeeId == EmployeeId).OrderBy(x => x.SortOrder).ToLookup(x => x.ParentId);
        var pending = new Stack<FolderDestination>(); pending.Push(new(new(EmployeeId), "В работе")); var result = new List<WorkFolderChoice>();
        while (pending.TryPop(out var node))
        {
            counts.TryGetValue(node.Key, out int count); result.Add(new(node.Key, node.Caption, count == 0 ? false : count == ids.Length ? true : null));
            foreach (var child in children[node.Key.FolderId].Reverse()) pending.Push(new(child.Key, node.Caption + " / " + child.Name));
        }
        Folders = result.AsReadOnly();
    }
    /// <summary>Accepts at most one command; a second event observes the same task instead of duplicating a write.</summary>
    private Task Enqueue(Func<Task> action)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (FolderEditor is not null) return Task.CompletedTask;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        active = completion.Task; IsBusy = true;
        if (!queue.Writer.TryWrite(new(action, completion))) throw new InvalidOperationException("Work queue invariant violated.");
        Changed(); return active;
    }
    /// <summary>Single consumer awaits actual events, observes errors and completes every accepted command, including during shutdown.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync())
        {
            try { lifetime.Token.ThrowIfCancellationRequested(); await job.Action(); }
            catch (OperationCanceledException) { Status = "Операция отменена. Обновите данные для проверки результата."; }
            catch (DocumentWorkException error) { Status = $"{error.Message} Код: {error.DiagnosticReference}"; }
            catch (TimeoutException) { Status = "Время ожидания истекло. Обновите данные."; }
            catch (Exception) { Status = "Не удалось выполнить действие. Обновите данные."; }
            finally { IsBusy = false; Changed(); job.Completion.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Stops producers, cancels I/O and awaits consumer/child completion; no UI-thread blocking.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (FolderEditor is { } child) await child.DisposeAsync(); await consumer; lifetime.Dispose(); }
    private sealed record Job(Func<Task> Action, TaskCompletionSource Completion);
}
