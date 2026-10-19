using System.ComponentModel;
using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Элемент дерева рабочих папок с постоянным идентификатором автоматизации; не требует типов WPF.</summary>
public sealed class FolderNode : INotifyPropertyChanged
{
    private string name;
    private readonly ObservableCollection<FolderNode> children;
    private bool expanded, selected;
    /// <summary>Создаёт элемент навигации из разрешённой рабочей области; каждый поставщик записи повторно проверяет полномочия.</summary>
    public FolderNode(WorkFolderKey key, string name, IReadOnlyList<FolderNode> children, bool canManageFolders = false, bool canManageWork = false, FolderCounter? counter = null)
    {
        Key = key; this.name = name; Counter = counter; CanCreate = canManageFolders; CanManageWork = canManageWork || canManageFolders;
        this.children = new(children); Children = new(this.children); expanded = key.FolderId is null;
    }
    /// <summary>Идентификаторы владельца и папки сохраняются при переименовании, меняется только подпись.</summary>
    public WorkFolderKey Key { get; }
    /// <summary>Сохранённая подпись папки; уведомления сохраняют выбор и раскрытие дерева при переименовании.</summary>
    public string Name => name;
    /// <summary>Числа документов непосредственно в папке из достоверной рабочей области; потомки не учитываются.</summary>
    public FolderCounter? Counter { get; private set; }
    /// <summary>Форматирует счётчик по правилам прежней системы отдельно от редактируемого имени.</summary>
    public string Caption => Counter is null ? Name : Counter.Unread > 0 ? $"{Name} ({Counter.Unread}/{Counter.Total})" : $"{Name} ({Counter.Total})";
    /// <summary>Выделяет папки с непрочитанными документами.</summary>
    public bool HasUnread => Counter?.Unread > 0;
    /// <summary>Упорядоченные дочерние элементы с уведомлениями о подтверждённых добавлениях; изменениями владеет ArchiveViewModel.</summary>
    public ReadOnlyObservableCollection<FolderNode> Children { get; }
    /// <summary>Разрешает редактировать только собственные папки; поставщик повторно проверяет права при каждой записи.</summary>
    public bool CanRename => CanCreate && Key.FolderId.HasValue;
    /// <summary>Удалять можно только собственные некорневые папки; поставщик повторно проверяет идентификатор и всё текущее поддерево.</summary>
    public bool CanDelete => CanCreate && Key.FolderId.HasValue;
    /// <summary>Собственные корни и папки принимают новые дочерние элементы; замещаемые архивы — нет.</summary>
    public bool CanCreate { get; }
    /// <summary>Разрешает работу от имени уполномоченного сотрудника независимо от управления папками; SQL повторно проверяет каждое действие.</summary>
    public bool CanManageWork { get; }
    /// <summary>Двустороннее состояние раскрытия; создание раскрывает путь назначения, не сворачивая другие ветви.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; Changed(nameof(IsExpanded)); } }
    /// <summary>Передаёт выбор из модели в представление после создания и обновления; выбор пользователя поступает через SelectFolderAsync.</summary>
    public bool IsSelected { get => selected; internal set { if (selected == value) return; selected = value; Changed(nameof(IsSelected)); } }
    /// <summary>Отслеживается привязкой заголовка дерева WPF.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    internal void ApplyName(string value) { name = value; Changed(nameof(Name)); Changed(nameof(Caption)); }
    internal void Append(FolderNode child) => children.Add(child);
    internal void ApplyCounter(FolderCounter? counter) { Counter = counter; Changed(nameof(Counter)); Changed(nameof(Caption)); Changed(nameof(HasUnread)); }
    private void Changed(string property) => PropertyChanged?.Invoke(this, new(property));
    /// <summary>Постоянный селектор для целевого средства проверки интерфейса Windows.</summary>
    public string AutomationId => $"Folder.{Key.EmployeeId}.{Key.FolderId ?? 0}";
    /// <summary>Автоматически раскрываются только корни сотрудников; глубокие уровни папок WPF загружает по требованию.</summary>
    public bool IsRoot => Key.FolderId is null;
}

/// <summary>Контроллер чтения MVVM и наблюдаемое состояние дерева архива, постраничного рабочего списка и карточки метаданных.</summary>
/// <remarks>
/// The View owns this framework-neutral controller and calls/awaits its methods on the presentation context. It owns bounded
/// request slots; shutdown also drains the optional message queue and disposes the image preview.
/// After metadata authorization, messages and the main-image preview load independently without marking documents read.
/// Every load has visible busy/error/cancel state. Changing a folder clears old documents and the card immediately.
/// </remarks>
public sealed class ArchiveViewModel(ArchiveBrowser browser, PreviewViewModel? preview = null, MessageViewModel? messages = null, MessageReadViewModel? readMarks = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation navigation = new();
    private readonly LatestOperation selection = new();
    private readonly LatestOperation external = new();
    private IReadOnlyList<FolderNode> folders = [];
    private IReadOnlyList<WorkDocument> documents = [];
    private DocumentDetails? details;
    private FolderNode? selectedFolder;
    private WorkDocument? selectedDocument;
    private string status = "Загрузка архива…";
    private string error = "";
    private bool busy, cardBusy, hasMore;
    private int offset;
    private long selectionVersion;
    /// <summary>Необязательная панель изображения только для чтения, принадлежащая модели архива; отсутствует в проверках и демонстрации только метаданных.</summary>
    public PreviewViewModel? Preview { get; } = preview;
    /// <summary>Необязательный контроллер чтения сообщений; принадлежит архиву и завершает работу вместе с ним.</summary>
    public MessageViewModel? Messages { get; } = messages;
    /// <summary>Необязательный владелец изменения сообщений и автоматического прочтения; создаётся MainWindow и завершается до общей истории.</summary>
    public MessageReadViewModel? ReadMarks { get; } = readMarks;
    /// <summary>Постоянные идентификаторы выбранных заданий, по которым пассивное представление сохраняет множественный выбор при обновлении прочитанности.</summary>
    public IReadOnlyList<int> SelectedWorkItemIds { get; private set; } = [];
    /// <summary>Синхронная защита замены: представление восстанавливает сохранённые идентификаторы, не считая сброс ItemsSource вводом пользователя.</summary>
    public bool IsReconcilingSelection { get; private set; }

    /// <summary>Делает чтение заданий и автоматические отметки недействительными до перехода общего View в контекст без заданий.</summary>
    /// <remarks>Does not modify memberships or clear the authorized tree. Late completions of owned request slots are rejected.</remarks>
    public void DeactivateReadContext()
    {
        navigation.Cancel(); selection.Cancel(); external.Cancel(); selectionVersion++;
        ReadMarks?.CancelAutomatic(); Preview?.Clear(); Messages?.Clear();
        SelectedWorkItemIds = []; SelectedDocument = null; Details = null;
        if (SelectedFolder is { } folder) folder.IsSelected = false;
    }

    /// <summary>Уведомляет владеющий контекст представления, когда текущий запрос обновляет видимое состояние.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Проверенная иерархия текущей рабочей области прошедшего проверку подлинности пользователя.</summary>
    public IReadOnlyList<FolderNode> Folders { get => folders; private set => Set(ref folders, value); }
    /// <summary>Только текущая ограниченная страница; заменяется целиком после успешной загрузки.</summary>
    public IReadOnlyList<WorkDocument> Documents { get => documents; private set => Set(ref documents, value); }
    /// <summary>Текущая карточка метаданных; немедленно очищается при смене выбора или контекста.</summary>
    public DocumentDetails? Details { get => details; private set => Set(ref details, value); }
    /// <summary>Папка, список которой отображается или загружается.</summary>
    public FolderNode? SelectedFolder { get => selectedFolder; private set => Set(ref selectedFolder, value); }
    /// <summary>Видимая строка, запрошенная пользователем независимо от завершения загрузки карточки.</summary>
    public WorkDocument? SelectedDocument { get => selectedDocument; private set => Set(ref selectedDocument, value); }
    /// <summary>Видимая пользователю информация о загрузке, пустом результате, отмене или диапазоне страниц.</summary>
    public string Status { get => status; private set => Set(ref status, value); }
    /// <summary>Безопасное описание ошибки с возможным действием; не содержит сообщения драйвера или содержимого документа.</summary>
    public string Error { get => error; private set => Set(ref error, value); }
    /// <summary>Запрос навигации или списка ещё принадлежит выделенному месту навигации.</summary>
    public bool IsBusy { get => busy; private set => Set(ref busy, value); }
    /// <summary>Выделенное место метаданных загружает выбранный документ.</summary>
    public bool IsCardBusy { get => cardBusy; private set => Set(ref cardBusy, value); }
    /// <summary>Разрешает переход вперёд только после успешного результата проверки следующей страницы.</summary>
    public bool HasMore { get => hasMore; private set => Set(ref hasMore, value); }
    /// <summary>Начало текущей страницы в серверном порядке.</summary>
    public int Offset { get => offset; private set => Set(ref offset, value); }

    /// <summary>Загружает разрешённую навигацию и первый корневой список. Для незарегистрированного имени входа явно показывает пустую рабочую область.</summary>
    public async Task RefreshAsync()
    { await RefreshCoreAsync(SelectedFolder?.Key); if (Error.Length == 0) ReadMarks?.Reconciled(); }

    /// <summary>Согласует действие рабочей области, сохраняя текущую ограниченную страницу, если её папка существует.</summary>
    /// <remarks>Uses authoritative direct-folder counters to clamp a vanished last page before the list read.
    /// Unlike initial RefreshAsync, this does not force page zero after each write. No hidden card is probed.</remarks>
    public async Task RefreshCurrentAsync()
    { await RefreshCoreAsync(SelectedFolder?.Key, Offset); if (Error.Length == 0) ReadMarks?.Reconciled(); }

    private async Task RefreshCoreAsync(WorkFolderKey? previous, int requestedOffset = 0)
    {
        external.Cancel();
        ReadMarks?.CancelAutomatic(); SelectedWorkItemIds = [];
        selectionVersion++; Preview?.Clear(); Messages?.Clear(); selection.Cancel(); Details = null; SelectedDocument = null; Documents = []; Error = ""; HasMore = false;
        bool applied = false;
        await navigation.RunAsync(browser.LoadWorkspaceAsync, snapshot =>
        {
            Folders = BuildTree(snapshot);
            SelectedFolder = Flatten(Folders).FirstOrDefault(x => x.Key == previous) ?? Folders.FirstOrDefault();
            Status = Folders.Count == 0 ? "Для текущей учётной записи нет доступного рабочего архива." : "Выберите папку.";
            applied = true;
        }, ReportError, value => IsBusy = value);
        if (applied && SelectedFolder is { } folder)
        {
            int restoredOffset = folder.Key == previous ? requestedOffset : 0;
            if (folder.Counter is { } count) restoredOffset = Math.Min(restoredOffset, Math.Max(0, (count.Total - 1) / 100) * 100);
            await SelectFolderPageAsync(folder, restoredOffset);
        }
    }

    /// <summary>Меняет видимую папку и сбрасывает разбиение на страницы, делая прежнюю карточку недействительной до загрузки.</summary>
    public Task SelectFolderAsync(FolderNode folder)
        => SelectFolderPageAsync(folder, 0);
    private Task SelectFolderPageAsync(FolderNode folder, int pageOffset)
    {
        folder = Flatten(Folders).FirstOrDefault(x => x.Key == folder.Key) ?? throw new ArgumentException("Folder is not in the visible workspace.");
        if (SelectedFolder is { } previous) previous.IsSelected = false;
        SelectedFolder = folder;
        // Сначала задаём модель, чтобы уведомления выбора WPF не запустили второе чтение той же папки.
        var parents = Flatten(Folders).SelectMany(x => x.Children.Select(child => (child.Key, Parent: x))).ToDictionary(x => x.Key, x => x.Parent);
        var current = folder;
        while (parents.TryGetValue(current.Key, out var parent)) { parent.IsExpanded = true; current = parent; }
        folder.IsSelected = true;
        return LoadPageAsync(pageOffset);
    }

    /// <summary>Меняет одну страницу с сохранением серверного порядка; интерфейс разрешает действия только при известных границах.</summary>
    public Task ChangePageAsync(int direction) => direction switch
    {
        1 when HasMore => LoadPageAsync(Offset + 100),
        -1 when Offset >= 100 => LoadPageAsync(Offset - 100),
        _ => Task.CompletedTask
    };

    /// <summary>Текущий порядок всего рабочего списка; пустое значение сохраняет исходный порядок по времени сообщения.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Подготавливает исходный порядок до навигации, избегая чтения ранее выбранной папки.</summary>
    public void ConfigureSort(DocumentSort sort) { ArgumentNullException.ThrowIfNull(sort); Sort = sort; }

    /// <summary>Делает прежние страницу и карточку недействительными и ожидает новую первую страницу через принадлежащее модели место навигации.</summary>
    public Task SetSortAsync(DocumentSort sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        if (Sort.Equals(sort)) return Task.CompletedTask;
        Sort = sort; return LoadPageAsync(0);
    }

    /// <summary>Сохраняет одиночный или множественный выбор интерфейса по постоянным идентификаторам заданий до загрузки необязательной карточки одного документа.</summary>
    public Task SelectDocumentsAsync(IReadOnlyList<WorkDocument> selected, bool allowSingleCard = true)
    {
        if (selected.Any(d => !Documents.Contains(d))) throw new ArgumentException("Selection is not in the current page.");
        SelectedWorkItemIds = selected.Select(d => d.WorkItemId).Distinct().ToArray();
        return SelectDocumentAsync(allowSingleCard && selected.Count == 1 ? selected[0] : null);
    }
    /// <summary>Очищает видимые выбор заданий и карточку, не меняя папку или разбиение на страницы.</summary>
    public void ClearDocumentSelection() { SelectedWorkItemIds = []; SelectedDocument = null; Details = null; selection.Cancel(); ReadMarks?.CancelAutomatic(); Preview?.Clear(); Messages?.Clear(); }

    /// <summary>Загружает метаданные видимой строки и необязательный предварительный просмотр, отклоняя устаревшие завершения на каждом шаге.</summary>
    public async Task SelectDocumentAsync(WorkDocument? document)
    {
        external.Cancel();
        ReadMarks?.CancelAutomatic(); long version = ++selectionVersion; Preview?.Clear(); Messages?.Clear();
        selection.Cancel(); Details = null; SelectedDocument = document; Error = "";
        if (document is null || SelectedFolder is null) return;
        if (!Documents.Contains(document)) throw new ArgumentException("Document is not in the current page.");
        var folder = SelectedFolder.Key;
        await selection.RunAsync(token => browser.LoadDocumentAsync(folder, document.DocumentId, token), result =>
        {
            Details = result;
            if (result is null) Status = "Документ больше недоступен в этой папке. Обновите список.";
        }, ReportError, value => IsCardBusy = value);
        if (version == selectionVersion && Details is { } selected)
        {
            ReadMarks?.ArmAutomatic(selected.DocumentId, !document.IsRead);
            if (Preview is { } viewport) await viewport.RunContentSelectionAsync(
                () => viewport.SelectDocumentAsync(folder, selected),
                () => Messages?.SelectAsync(folder, selected.DocumentId) ?? Task.CompletedTask,
                () => version == selectionVersion && Details == selected && SelectedFolder?.Key == folder);
            else if (Messages is not null) await Messages.SelectAsync(folder, selected.DocumentId);
        }
    }

    /// <summary>Повторно загружает счётчики и текущую страницу после отметок, не открывая изображение заново и не возобновляя автоматическое прочтение после явной отметки «не прочитано».</summary>
    /// <remarks>The navigation slot invalidates superseded results. Selection may change during I/O; the currently selected IDs
    /// are retained at apply time, not the initiating mark's IDs. No UI dependency; the view restores these IDs synchronously.</remarks>
    public async Task ReconcileReadAsync()
    {
        external.Cancel();
        if (SelectedFolder is not { } folder) return;
        int pageOffset = Offset; bool applied = false, reloadWorkspace = false; Exception? failure = null;
        await navigation.RunAsync(async token =>
        {
            var workspace = await browser.LoadWorkspaceAsync(token);
            var page = await browser.LoadDocumentsAsync(folder.Key, new(pageOffset, sort: Sort), token);
            return (workspace, page);
        }, result =>
        {
            var currentKeys = Flatten(Folders).Select(n => n.Key).ToHashSet();
            var returnedKeys = result.workspace.Employees.Select(e => new WorkFolderKey(e.Id)).Concat(result.workspace.Folders.Select(f => f.Key)).ToHashSet();
            if (!currentKeys.SetEquals(returnedKeys)) { reloadWorkspace = true; return; }
            var counts = result.workspace.Counters.ToDictionary(c => c.Key);
            foreach (var node in Flatten(Folders)) node.ApplyCounter(counts.GetValueOrDefault(node.Key));
            IsReconcilingSelection = true;
            try
            {
                var ids = SelectedWorkItemIds.ToHashSet(); int? selected = SelectedDocument?.WorkItemId;
                SelectedWorkItemIds = result.page.Items.Where(d => ids.Contains(d.WorkItemId)).Select(d => d.WorkItemId).ToArray();
                SelectedDocument = result.page.Items.FirstOrDefault(d => d.WorkItemId == selected);
                Documents = result.page.Items; HasMore = result.page.HasMore; applied = true;
                Status = Documents.Count == 0 ? "В папке нет документов." : $"Документы {pageOffset + 1}–{pageOffset + Documents.Count}";
                if (SelectedDocument is null) { Details = null; Preview?.Clear(); }
            }
            finally { IsReconcilingSelection = false; }
        }, error => { failure = error; ReportError(error); }, value => IsBusy = value);
        if (failure is not null) throw failure;
        if (reloadWorkspace) { await RefreshCoreAsync(SelectedFolder?.Key); return; }
        if (applied && SelectedDocument is { } current && SelectedFolder is { } currentFolder && Messages is not null)
            await Messages.SelectAsync(currentFolder.Key, current.DocumentId);
        else if (applied) Messages?.Clear();
    }

    /// <summary>Обновляет последствия отправки для сообщений и заданий, затем выбирает сохранённый следующий идентификатор, только если навигация всё ещё относится к источнику отправки.</summary>
    /// <remarks>Used after composer close. Stable IDs survive resorting; an unavailable successor clears selection.
    /// Caller owns this task; normal navigation cancellation/error handling remains in the existing read slots.</remarks>
    public async Task ReconcileSendAsync(WorkFolderKey source, int? sentDocumentId, int? nextDocumentId, bool advance)
    {
        bool same = SelectedFolder?.Key == source && SelectedDocument?.DocumentId == sentDocumentId;
        long version = selectionVersion;
        await ReconcileReadAsync();
        if (!advance || !same || version != selectionVersion || SelectedFolder?.Key != source || nextDocumentId is null) return;
        var next = Documents.FirstOrDefault(d => d.DocumentId == nextDocumentId);
        IsReconcilingSelection = true;
        try { SelectedWorkItemIds = next is null ? [] : [next.WorkItemId]; PropertyChanged?.Invoke(this, new(nameof(Documents))); }
        finally { IsReconcilingSelection = false; }
        await SelectDocumentsAsync(next is null ? [] : [next]);
    }

    /// <summary>Отменяет незавершённое чтение; содержимое ранее выбранного документа остаётся очищенным.</summary>
    public void Cancel() { external.Cancel(); ReadMarks?.Cancel(); selectionVersion++; navigation.Cancel(); selection.Cancel(); Preview?.Cancel(); Messages?.Cancel(); Status = "Загрузка отменена."; }

    /// <summary>Повторно запрашивает разрешённую рабочую область, текущую страницу и карточку после уведомлений, не сбрасывая неизменившиеся навигацию и изображения.</summary>
    /// <remarks>
    /// Called on the presentation context by NotificationCoordinator through the WPF dispatcher. All I/O uses
    /// existing ArchiveBrowser reads; no database contracts or writes change. User navigation cancels this slot.
    /// Cancellation is checked at apply time even if a provider ignored it. Rebuilt trees retain expansion by ID;
    /// deleted/unauthorized selections clear their card and preview. This does not mark messages read or rearm auto-read.
    /// </remarks>
    public async Task ReconcileExternalAsync(NotificationBatch batch, CancellationToken cancellationToken)
    {
        if (IsBusy || IsCardBusy || cancellationToken.IsCancellationRequested) return;
        var key = SelectedFolder?.Key;
        int pageOffset = Offset;
        int? selectedId = SelectedDocument?.DocumentId;
        long version = selectionVersion;
        bool applied = false, refreshImage = false;
        Exception? failure = null;
        await external.RunAsync(async token =>
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, cancellationToken);
            var workspace = await browser.LoadWorkspaceAsync(linked.Token);
            var tree = BuildTree(workspace);
            var target = Flatten(tree).FirstOrDefault(n => n.Key == key) ?? tree.FirstOrDefault();
            int newOffset = target?.Key == key ? pageOffset : 0;
            var page = target is null ? new DocumentPage([], false) : await browser.LoadDocumentsAsync(target.Key, new(newOffset, sort: Sort), linked.Token);
            var details = target is not null && target.Key == key && selectedId is { } id && page.Items.Any(d => d.DocumentId == id)
                ? await browser.LoadDocumentAsync(target.Key, id, linked.Token) : null;
            return (tree, target, page, details, newOffset);
        }, result =>
        {
            if (cancellationToken.IsCancellationRequested || version != selectionVersion || SelectedFolder?.Key != key) return;
            var old = Flatten(Folders).ToArray(); var fresh = Flatten(result.tree).ToArray();
            bool structureSame = old.Length == fresh.Length && old.Zip(fresh).All(pair => pair.First.Key == pair.Second.Key
                && pair.First.CanCreate == pair.Second.CanCreate && pair.First.Children.Select(n => n.Key).SequenceEqual(pair.Second.Children.Select(n => n.Key)));
            var expanded = old.ToDictionary(n => n.Key, n => n.IsExpanded);
            IsReconcilingSelection = true;
            try
            {
                if (structureSame)
                    foreach (var pair in old.Zip(fresh)) { pair.First.ApplyName(pair.Second.Name); pair.First.ApplyCounter(pair.Second.Counter); }
                else
                {
                    foreach (var node in fresh) if (expanded.TryGetValue(node.Key, out bool wasExpanded)) node.IsExpanded = wasExpanded;
                    SelectedFolder = fresh.FirstOrDefault(n => n.Key == result.target?.Key);
                    if (SelectedFolder is not null) SelectedFolder.IsSelected = true;
                    Folders = result.tree;
                }
                var selected = SelectedWorkItemIds.ToHashSet();
                int? workId = SelectedDocument?.WorkItemId;
                SelectedWorkItemIds = result.page.Items.Where(d => selected.Contains(d.WorkItemId)).Select(d => d.WorkItemId).ToArray();
                SelectedDocument = result.page.Items.FirstOrDefault(d => d.WorkItemId == workId);
                refreshImage = result.details is not null && (Details?.MainImageId != result.details.MainImageId
                    || Details?.ModifiedAt != result.details.ModifiedAt
                    || Details?.SavedAt != result.details.SavedAt
                    || batch.Notifications.Any(n => n.Kind == DatabaseNotificationKind.Document && n.DocumentId == selectedId));
                Details = result.details; Documents = result.page.Items; Offset = result.newOffset; HasMore = result.page.HasMore; Error = "";
                if (SelectedDocument is null || Details is null) { Preview?.Clear(); Messages?.Clear(); ReadMarks?.CancelAutomatic(); }
                Status = Documents.Count == 0 ? "В папке нет документов." : $"Документы {Offset + 1}–{Offset + Documents.Count}";
                applied = true;
            }
            finally { IsReconcilingSelection = false; }
        }, error => { if (!cancellationToken.IsCancellationRequested) { failure = error; ReportError(error); } }, _ => { });
        if (failure is not null) throw failure;
        if (applied && !cancellationToken.IsCancellationRequested && version == selectionVersion && SelectedFolder is { } current && Details is { } card)
        {
            await Task.WhenAll(Messages?.RefreshCurrentAsync(cancellationToken) ?? Task.CompletedTask,
                refreshImage && Preview is not null ? Preview.RefreshCurrentAsync(current.Key, card, cancellationToken) : Task.CompletedTask);
        }
    }

    /// <summary>Показывает зарегистрированную ошибку представления, не раскрывая произвольные сообщения исключений.</summary>
    public void ShowInteractionFailure() { Error = "Не удалось выполнить действие. Подробности записаны в журнале."; }

    /// <summary>Применяет подтверждённое переименование по идентификатору, сохраняя текущие папку, документ и страницу, даже если выбор изменился во время сохранения.</summary>
    /// <remarks>The owner disables workspace refresh while the rename dialog exists, so a pre-write hierarchy read cannot overwrite this label.</remarks>
    public void ApplyRenamedFolder(WorkFolder folder)
    {
        Flatten(Folders).FirstOrDefault(x => x.Key == folder.Key)?.ApplyName(folder.Name);
    }

    /// <summary>Добавляет и выбирает подтверждённый дочерний элемент, очищает прежние список, карточку и просмотр и отменяет устаревшее чтение.</summary>
    /// <remarks>The owner prevents workspace refresh during the editor lifetime. Called/awaited on the presentation context.</remarks>
    public Task ApplyCreatedFolderAsync(WorkFolder folder)
    {
        var nodes = Flatten(Folders).ToArray();
        var parent = nodes.FirstOrDefault(x => x.Key == new WorkFolderKey(folder.Key.EmployeeId, folder.ParentId));
        if (folder.Key.FolderId is null || parent?.CanCreate != true || nodes.Any(x => x.Key == folder.Key))
            throw new ArgumentException("Created folder does not match the visible destination.", nameof(folder));
        var child = new FolderNode(folder.Key, folder.Name, [], true, counter: new(folder.Key, 0, 0));
        parent.Append(child);
        return SelectFolderAsync(child);
    }

    /// <summary>Повторно загружает достоверное состояние после удаления; выбирает сохранившегося родителя, только если выбор находился в удалённом поддереве.</summary>
    /// <remarks>Clears stale documents/card/preview before the asynchronous read. Navigation elsewhere during confirmation is retained.</remarks>
    public Task ApplyDeletedFolderAsync(FolderDeletion deletion)
    {
        var target = Flatten(Folders).FirstOrDefault(x => x.Key == deletion.Folder);
        bool selectionRemoved = target is not null && Flatten([target]).Any(x => x.Key == SelectedFolder?.Key);
        return RefreshCoreAsync(selectionRemoved ? deletion.Parent : SelectedFolder?.Key);
    }

    /// <summary>Согласует всё упорядоченное дерево после подтверждённого перемещения и раскрывает и выбирает перемещённый источник, как перетаскивание в прежней системе.</summary>
    public Task ApplyMovedFolderAsync(WorkFolder folder) => RefreshCoreAsync(folder.Key);

    /// <summary>Показывает безопасный результат перемещения из контроллера, когда у перетаскивания нет собственного диалога ошибки.</summary>
    public void ShowFolderOperationError(string message) => Error = message;

    /// <summary>Отменяет и наблюдает завершение метаданных, навигации и необязательного просмотра при закрытии окна архива.</summary>
    public async ValueTask DisposeAsync() { await external.DisposeAsync(); if (ReadMarks is not null) await ReadMarks.DisposeAsync(); selectionVersion++; Preview?.Cancel(); Messages?.Cancel(); await navigation.DisposeAsync(); await selection.DisposeAsync(); if (Preview is not null) await Preview.DisposeAsync(); if (Messages is not null) await Messages.DisposeAsync(); }

    /// <summary>Добавляет одну ограниченную упорядоченную порцию, не перезапуская изображение, карточку или выбор для отметки прочтения.</summary>
    public Task LoadMoreAsync()
    {
        if (IsBusy || !HasMore || SelectedFolder is not { } folder) return Task.CompletedTask;
        int next = checked(Offset + 100); var request = new PageRequest(next, sort: Sort);
        return navigation.RunAsync(token => browser.LoadDocumentsAsync(folder.Key, request, token), page =>
        {
            Documents = Documents.Concat(page.Items).DistinctBy(row => row.WorkItemId).ToArray();
            Offset = next; HasMore = page.HasMore; Error = ""; Status = $"Документы: {Documents.Count}.";
        }, ReportError, value => IsBusy = value);
    }

    private Task LoadPageAsync(int newOffset)
    {
        external.Cancel();
        if (SelectedFolder is null) return Task.CompletedTask;
        ReadMarks?.CancelAutomatic(); SelectedWorkItemIds = [];
        selectionVersion++; Preview?.Clear(); Messages?.Clear();
        selection.Cancel(); Details = null; SelectedDocument = null; Documents = []; HasMore = false; Error = "";
        Offset = newOffset; Status = "Загрузка документов…";
        var key = SelectedFolder.Key;
        var request = new PageRequest(newOffset, sort: Sort);
        return navigation.RunAsync(token => browser.LoadDocumentsAsync(key, request, token), page =>
        {
            Documents = page.Items; HasMore = page.HasMore;
            Status = page.Items.Count == 0 ? "В папке нет документов." : $"Документы {newOffset + 1}–{newOffset + page.Items.Count}";
        }, ReportError, value => IsBusy = value);
    }

    private void ReportError(Exception exception)
    {
        Error = exception switch
        {
            ArchiveAccessException access => $"{access.Message} Код: {access.DiagnosticReference}",
            TimeoutException => "Время ожидания архива истекло. Повторите обновление.",
            _ => "Не удалось загрузить архив. Подробности записаны в журнале."
        };
        Status = "Ошибка загрузки.";
    }

    /// <summary>Строит уже проверенную иерархию владельцев в порядке L с корнем для каждого уполномоченного сотрудника.</summary>
    private static IReadOnlyList<FolderNode> BuildTree(ArchiveWorkspace snapshot)
    {
        var children = snapshot.Folders.OrderBy(x => x.SortOrder).ToLookup(x => (x.Key.EmployeeId, x.ParentId));
        var editableOwners = snapshot.Employees.Where(x => x.CanManageFolders).Select(x => x.Id).ToHashSet();
        var counts = snapshot.Counters.ToDictionary(x => x.Key);
        var built = new Dictionary<WorkFolderKey, FolderNode>();
        var pending = new Stack<(WorkFolderKey Key, string Name, bool Visited)>();
        foreach (var employee in snapshot.Employees) pending.Push((new(employee.Id), $"В работе ({employee.Name})", false));
        while (pending.TryPop(out var entry))
        {
            var descendants = children[(entry.Key.EmployeeId, entry.Key.FolderId)];
            if (entry.Visited)
            {
                var nodes = descendants.Select(x => built[x.Key]).ToArray();
                built[entry.Key] = new(entry.Key, entry.Name, nodes, editableOwners.Contains(entry.Key.EmployeeId), true, counts.GetValueOrDefault(entry.Key));
                // Раскрываем пути к непрочитанным потомкам, как при обновлениях исходного WorkFolderNode; не суммируем их счётчики.
                if (nodes.Any(n => n.HasUnread || n.IsExpanded)) built[entry.Key].IsExpanded = true;
            }
            else
            {
                pending.Push((entry.Key, entry.Name, true));
                foreach (var child in descendants) pending.Push((child.Key, child.Name, false));
            }
        }
        return snapshot.Employees.Select(x => built[new WorkFolderKey(x.Id)]).ToArray();
    }

    private static IEnumerable<FolderNode> Flatten(IEnumerable<FolderNode> roots)
    {
        var pending = new Stack<FolderNode>(roots.Reverse());
        while (pending.TryPop(out var node)) { yield return node; foreach (var child in node.Children.Reverse()) pending.Push(child); }
    }

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
