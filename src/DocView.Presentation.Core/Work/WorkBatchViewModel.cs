using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Намерение размещения с тремя состояниями: null сохраняет смешанную группу; true/false явно добавляет или удаляет все выбранные документы.</summary>
public sealed class WorkFolderChoice(WorkFolderKey key, string caption, bool? initial) : INotifyPropertyChanged
{
    private bool? present = initial;
    /// <summary>Зафиксированное разрешённое назначение сотрудника, включая корень null.</summary>
    public WorkFolderKey Key { get; } = key;
    /// <summary>Полный путь для виртуализированного списка папок WPF.</summary>
    public string Caption { get; } = caption;
    /// <summary>Исходное состояние принадлежности для выдачи только изменившихся намерений.</summary>
    public bool? Initial { get; } = initial;
    /// <summary>Редактируемое намерение; возврат к null оставляет смешанную принадлежность без изменений.</summary>
    public bool? Present { get => present; set { if (present == value) return; present = value; PropertyChanged?.Invoke(this, new(nameof(Present))); } }
    /// <summary>Постоянный идентификатор автоматизации интерфейса.</summary>
    public string AutomationId => $"WorkChoice.{Key.EmployeeId}.{Key.FolderId ?? 0}";
    /// <summary>Уведомляет привязки, не назначая работу с базой данных при изменении флажка.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
}

/// <summary>Событийный контроллер MVVM для изменений размещения зафиксированного множественного выбора или подтверждения завершения работы.</summary>
/// <remarks>One bounded Channel (capacity 1), one owning consumer on the presentation context; no timers/polling.
/// UI producers enqueue explicit actions. Duplicate actions share the active task; no unbounded backlog.
/// Shutdown cancels I/O, completes the writer and drains every accepted command before releasing resources.
/// Errors are observed inline; uncertain writes require explicit read before another attempt. Owns one folder-name editor.</remarks>
public sealed class WorkBatchViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly WorkBatchService service;
    private readonly ArchiveBrowser browser;
    private readonly FolderCreator creator;
    private readonly WorkHistoryViewModel? history;

    private readonly int[] ids;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Channel<Job> queue = Channel.CreateBounded<Job>(new BoundedChannelOptions(1) { SingleReader = true, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly Task consumer;
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Однократно фиксирует сотрудника, документы и режим; навигация главного окна не может перенаправить операцию.</summary>
    public WorkBatchViewModel(int employeeId, IReadOnlyList<int> documentIds, bool endWork, WorkBatchService service, ArchiveBrowser browser, FolderCreator creator, WorkHistoryViewModel? history = null)
    { EmployeeId = employeeId; ids = documentIds.ToArray(); EndWork = endWork; this.service = service; this.browser = browser; this.creator = creator; this.history = history; consumer = ConsumeAsync(); }
    /// <summary>Зафиксированный уполномоченный сотрудник задания; поставщик повторно проверяет этот идентификатор.</summary>
    public int EmployeeId { get; }
    /// <summary>Управление папками остаётся разрешённым только владельцу, даже когда работа разрешена замещением.</summary>
    public bool CanManageFolders { get; private set; }
    /// <summary>Завершение работы требует явного подтверждения и удаляет все размещения зафиксированного сотрудника.</summary>
    public bool EndWork { get; }
    /// <summary>Явный выбор пользователя; остаётся false, пока пользователь не выберет прочтение сообщений.</summary>
    public bool ReadMessages { get; set; }
    /// <summary>Текущий разрешённый выбор; очищается до обновления и при ошибке чтения.</summary>
    public WorkBatchSnapshot? Snapshot { get; private set; }
    /// <summary>Состояния папок из одной рабочей области или снимка без отдельного запроса на каждую папку.</summary>
    public IReadOnlyList<WorkFolderChoice> Folders { get; private set; } = [];
    /// <summary>Понятный пользователю список зафиксированных документов; отображается в виртуализированном списке.</summary>
    public IReadOnlyList<string> Documents => Snapshot?.Documents.Select(x => $"{x.DocumentId}: {x.Title}").ToArray() ?? [];
    /// <summary>Одна принятая операция владеет очередью и состоянием занятости интерфейса.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Безопасный результат без исходной ошибки драйвера или содержимого сообщения.</summary>
    public string Status { get; private set; } = "Загрузка…";
    /// <summary>Сохраняемое требование согласования основного списка после записи принадлежности или папок.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Запрещает повторы после потенциально зафиксированной записи до успешного явного чтения.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Подтверждённые счётчики сохраняются при отмене последующей работы представления.</summary>
    public WorkBatchReceipt? Receipt { get; private set; }
    /// <summary>Принадлежащий модели дочерний редактор для создания назначения без изменения зафиксированных документов.</summary>
    public IFolderNameEditor? FolderEditor { get; private set; }
    /// <summary>Подтвердить можно только загруженное согласованное состояние; завершение работы требует хотя бы одного размещения.</summary>
    public bool CanApply => !disposed && !IsBusy && FolderEditor is null && !RequiresRefresh && Receipt is null && Snapshot is not null &&
        (!EndWork || Snapshot.Documents.Any(x => x.Placements.Count > 0));
    /// <summary>Изменения состояния вызываются в контексте представления вызывающего кода.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Явное обновление отбрасывает подготовленные изменения флажков и согласует неопределённую запись, не повторяя её.</summary>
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
    /// <summary>Фиксирует намерения флажков до постановки в очередь; открытие или отмена окна никогда не вызывают этот метод.</summary>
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
    /// <summary>Использует общий редактор папок с зафиксированным родителем; один дочерний редактор запрещает действия очереди до закрытия.</summary>
    public IFolderNameEditor BeginCreateFolder(WorkFolderKey parent)
    {
        if (!CanCreateFolderAt(parent)) throw new InvalidOperationException("Folder creation unavailable.");
        FolderEditor = new FolderCreateViewModel(new(parent, "", [], true), creator); Changed(); return FolderEditor;
    }
    /// <summary>Переносимые полномочия назначения, общие для Views и фактической операции начала; замещающие сотрудники не могут создавать папки.</summary>
    public bool CanCreateFolderAt(WorkFolderKey? parent) => parent is { } key && CanManageFolders && CanApply && !EndWork && Folders.Any(x => x.Key == key);
    /// <summary>Повторно загружает назначения после закрытия дочернего окна с сохранением подготовленных явных изменений существующих папок.</summary>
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
    /// <summary>Однократно вычисляет счётчики принадлежности, затем последовательно строит пути, избегая обращений к базе на каждую папку и квадратичных обходов.</summary>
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
    /// <summary>Принимает не более одной команды; второе событие наблюдает ту же задачу, не дублируя запись.</summary>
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
    /// <summary>Единственный потребитель ожидает реальные события, наблюдает ошибки и завершает каждую принятую команду, в том числе при остановке.</summary>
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
    /// <summary>Останавливает производителей, отменяет ввод-вывод и ожидает завершения потребителя и дочернего окна без блокировки потока интерфейса.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); queue.Writer.TryComplete(); if (FolderEditor is { } child) await child.DisposeAsync(); await consumer; lifetime.Dispose(); }
    private sealed record Job(Func<Task> Action, TaskCompletionSource Completion);
}
