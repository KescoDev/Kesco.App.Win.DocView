using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Domain;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Строка общего DocGrid исходной системы, сохраняющая принадлежность источнику без вымышленного размещения в работе.</summary>
/// <remarks>Only Work is eligible for existing work/read-mark actions. Catalog/search rows have their own selectors;
/// incoming shared rows retain a distinct selector and no owner Work capability.
/// Mapping is bounded by the current server page and creates no visual containers.</remarks>
public sealed record ArchiveDocumentRow(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate,
    string Description, bool IsRead, string AccountingMarks, DateTime? MessageAt, string AutomationId, WorkDocument? Work)
{
    // Separate refresh snapshots must not compare equal: WPF caches item peers by equality,
    // but their item references are weak. Reusing a peer for a retired equal snapshot can
    // detach its cells from the live row. Business/selection identity remains AutomationId.
    private readonly object snapshotIdentity = new();

    /// <summary>Создаёт представление разрешённой рабочей строки, сохраняя прежний селектор автоматизации.</summary>
    public static ArchiveDocumentRow From(WorkDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, row.MessageAt, $"Document.{row.WorkItemId}", row);
    /// <summary>Создаёт представление общей строки с собственным селектором, без права изменять работу владельца или отмечать прочтение.</summary>
    public static ArchiveDocumentRow FromShared(WorkDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, row.MessageAt, $"SharedDocument.{row.WorkItemId}", null);
    /// <summary>Создаёт представление архивной строки; код документа не превращается в WorkItemId.</summary>
    public static ArchiveDocumentRow From(CatalogDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, null, $"Catalog.Document.{row.DocumentId}", null);
    /// <summary>Создаёт представление результата поиска без вымышленного размещения в работе и права изменения.</summary>
    public static ArchiveDocumentRow From(FoundDocument row) => new(row.DocumentId, row.Title, row.TypeName, row.Number, row.DocumentDate,
        row.Description, row.IsRead, row.AccountingMarks, null, $"Found.Document.{row.DocumentId}", null);
}

/// <summary>Независимый от среды координатор MVVM общего дерева навигации, DocGrid и области документа, повторяющий поведение исходной системы.</summary>
/// <remarks>The View calls and awaits methods on its context. Catalog owns a bounded queue; work owns its existing
/// request slots. Context switches cancel old reads and invalidate selection continuations. Preview/messages
/// remain owned by ArchiveViewModel; this coordinator owns/drains Catalog, Search, Shared and their subscriptions.
/// It performs no SQL, decoding, read marks or work mutations.</remarks>
public sealed partial class ArchiveWorkspaceViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ArchiveViewModel work;
    private readonly LatestOperation linkCapability = new();
    private readonly WorkspaceSelection selection = new();
    private string selectionError = "";
    private long selectionRevision;
    private IReadOnlyList<FoundDocument>? searchPage;
    private IReadOnlyList<SearchNavigationNode>? searchRoots;
    private IReadOnlyList<WorkDocument>? workPage;
    private IReadOnlyList<WorkDocument>? sharedPage;
    private IReadOnlyList<SharedFolderNode>? sharedRoots;
    private IReadOnlyList<CatalogDocument>? catalogPage;
    private IReadOnlyList<FolderNode>? workRoots;
    private IReadOnlyList<CatalogNavigationNode>? catalogRoots;
    private IReadOnlyList<CatalogDocumentNode>? pinnedRoots;
    private bool closed;
    private readonly HashSet<CatalogPath> expansions = [];
    /// <summary>Создаёт один координатор для главного окна; не читает каталог заранее.</summary>
    public ArchiveWorkspaceViewModel(ArchiveViewModel work, CatalogViewModel catalog, SearchResultsViewModel? search = null, WorkspaceDisplayViewModel? display = null, SharedFoldersViewModel? shared = null)
    { this.work = work; Catalog = catalog; Search = search; Shared = shared; this.display = display; work.PropertyChanged += Changed; catalog.PropertyChanged += Changed; if (search is not null) search.PropertyChanged += Changed; if (shared is not null) shared.PropertyChanged += Changed; if (work.ReadMarks is { } marks) marks.PropertyChanged += ReadMarksChanged; Publish(); }
    private readonly WorkspaceDisplayViewModel? display;
    /// <summary>Стиль текущего источника для настроек колонок; не заменяет проверку полномочий ReadContext.</summary>
    public DocumentListStyle ListStyle => IsShared ? Shared!.Selected?.Access == SharedFolderAccess.FullAccess ? DocumentListStyle.FullAccessWork : DocumentListStyle.SharedWork : IsSearch ? Search!.ReadContext is SavedQueryDocumentContext ? DocumentListStyle.SavedQuery : DocumentListStyle.Found :
        IsCatalog ? Catalog.ReadContext is DocumentNodeContext ? DocumentListStyle.Document : DocumentListStyle.Catalog :
        work.SelectedFolder is { CanManageWork: false } ? DocumentListStyle.SharedWork : DocumentListStyle.Work;
    /// <summary>Независимый контроллер навигации, настроек и разрешений архива; не управляет правами рабочих папок.</summary>
    public CatalogViewModel Catalog { get; }
    /// <summary>Источник Found и сохранённых запросов только для чтения; координатор владеет им и ожидает завершения его операций.</summary>
    public SearchResultsViewModel? Search { get; }
    /// <summary>Отдельный владелец чтения и полномочий общего доступа; чужой владелец не включается в обычное дерево Work.</summary>
    public SharedFoldersViewModel? Shared { get; }
    /// <summary>Общая таблица сейчас отображает зафиксированный контекст входящей общей папки.</summary>
    public bool IsShared { get; private set; }
    /// <summary>Истина только для Work; отсутствие Catalog не даёт возможностей Work.</summary>
    public bool IsWork => !IsCatalog && !IsSearch && !IsShared && !IsExternalFile;
    /// <summary>Общая таблица сейчас отображает Found или сохранённый запрос.</summary>
    public bool IsSearch { get; private set; }
    /// <summary>Корни каталога и работы используют общий TreeView исходной системы; коллекции заменяются только при изменении идентификаторов.</summary>
    public ObservableCollection<object> Folders { get; } = [];
    private IReadOnlyList<ExternalNavigationNode> externalRoots = [];
    /// <summary>Устанавливает связи источника без изменения текущего контекста SQL, выбора и изменённого черновика.</summary>
    public void ConfigureExternalNavigation(IReadOnlyList<ExternalNavigationNode> roots)
    {
        if (closed || externalRoots.Count != 0 || roots.Count > 4 || roots.Select(root => root.Kind).Distinct().Count() != roots.Count)
            throw new InvalidOperationException("External navigation is already configured or invalid.");
        externalRoots = roots.ToArray(); workRoots = null; Publish();
    }
    /// <summary>Текущее ограниченное представление общего списка с явными возможностями строк.</summary>
    public IReadOnlyList<ArchiveDocumentRow> Documents { get; private set; } = [];
    /// <summary>Общее представление View сейчас отображает данные каталога вместо рабочих данных.</summary>
    public bool IsCatalog { get; private set; }
    /// <summary>Истина только при публикации подтверждённого представления; обновления привязки View не должны порождать команды навигации.</summary>
    public bool IsApplyingState { get; private set; }
    /// <summary>Панель связей источника доступна только после повторной проверки наличия прямых связей для единственной текущей карточки.</summary>
    public bool HasDocumentLinks { get; private set; }
    /// <summary>Текущие метаданные с подтверждённым доступом для общей области документа.</summary>
    public DocumentDetails? Details => IsExternalFile ? null : IsShared ? Shared!.Details : IsSearch ? Search!.Details : IsCatalog ? Catalog.Details : work.Details;
    /// <summary>Фактический контекст источника доступной карточки общей таблицы без вымышленной принадлежности к работе.</summary>
    public DocumentReadContext? ReadContext => IsExternalFile ? null : IsShared ? Shared!.ReadContext : IsSearch ? Search!.ReadContext : IsCatalog ? Catalog.ReadContext : work.SelectedFolder is { } folder ? new WorkDocumentContext(folder.Key) : null;
    /// <summary>Текущий ход навигации.</summary>
    public string Status => IsShared ? Shared!.Status : IsSearch ? Search!.Status : IsCatalog ? Catalog.Status : work.Status;
    /// <summary>Безопасные сообщения об ошибках работы; ошибки каталога безопасно отображаются в Status.</summary>
    public string Error => selectionError.Length > 0 ? selectionError : IsShared ? Shared!.Error : IsSearch ? Search!.IntegrityError : IsCatalog ? "" : work.Error;
    /// <summary>Видимый выбор, проверенный источником и сопоставленный с экземплярами страниц текущего поколения.</summary>
    public IReadOnlyList<ArchiveDocumentRow> VisibleSelection => selection.Visible(Documents);
    /// <summary>Общее число выбранных идентификаторов активного источника, включая другие страницы.</summary>
    public int SelectedCount => selection.Count;
    /// <summary>Независимый снимок команды активного источника Work; поставщики обязаны повторно проверить каждый переданный идентификатор.</summary>
    public WorkDocument[] CaptureWorkSelection() => IsWork ? selection.Rows.Where(x => x.Work is not null).Select(x => x.Work!).ToArray() : [];
    /// <summary>Зафиксированные идентификаторы общего источника со всех выбранных страниц; служба записи ограничивает их и повторно проверяет полномочия.</summary>
    public int[] CaptureSharedSelection() => IsShared ? selection.Rows.Select(x => x.DocumentId).ToArray() : [];
    /// <summary>Зафиксированные архивные идентификаторы разных страниц без зависимости от источника и без вымышленной принадлежности к Work.</summary>
    public int[] CaptureMessageSelection() => CapturedMessageDocumentSelection.Supports(ReadContext) ? selection.Rows.Select(row => row.DocumentId).ToArray() : [];
    /// <summary>Включает сохранённые строки других страниц в исходное решение о чтении перед составлением сообщения.</summary>
    public bool HasUnreadMessageSelection => selection.Rows.Any(row => !row.IsRead);
    /// <summary>Явно очищает выбор на всех страницах и соответствующую область документа.</summary>
    public async Task ClearSelectionAsync() { if (!await PrepareNavigationAsync()) return; selection.Clear(); selectionError = ""; selectionRevision++; ClearSurface(); work.ClearDocumentSelection(); if (IsShared) Shared!.ClearDocumentSelection(); else if (IsSearch) Search!.ClearDocumentSelection(); else if (IsCatalog) Catalog.ClearDocumentSelection(); Publish(); }
    /// <summary>Текущая операция списка владеет соответствующим местом запроса.</summary>
    public bool IsBusy => IsPreparingNavigation || (IsShared ? Shared!.IsBusy : IsSearch ? (Search!.IsBusy || Search.IsWriting) : IsCatalog ? Catalog.IsBusy : work.IsBusy);
    /// <summary>Текущее состояние загрузки метаданных.</summary>
    public bool IsCardBusy => IsShared ? Shared!.IsCardBusy : IsSearch ? Search!.IsCardBusy : IsCatalog ? Catalog.IsBusy : work.IsCardBusy;
    /// <summary>Текущее смещение ограниченной выборки списка.</summary>
    public int Offset => IsShared ? Shared!.Offset : IsSearch ? Search!.Offset : IsCatalog ? Catalog.Offset : work.Offset;
    /// <summary>Наличие следующей порции текущего списка.</summary>
    public bool HasMore => IsShared ? Shared!.HasMore : IsSearch ? Search!.HasMore : IsCatalog ? Catalog.HasMore : work.HasMore;
    /// <summary>Текущий порядок поставщика, общий для команд заголовка и профилей отображения.</summary>
    public DocumentSort Sort => IsShared ? Shared!.Sort : IsSearch ? Search!.Sort : IsCatalog ? Catalog.Sort : work.Sort;
    /// <summary>Сохраняет цикл заголовка источника, сбрасывает данные отображения и ожидает первую страницу в серверном порядке.</summary>
    public Task SortByAsync(DocumentSortField field) => SetSortAsync(Sort.Click(field));
    /// <summary>Применяет уже проверенный профиль стиля без сортировки одной лишь текущей страницы.</summary>
    public async Task SetSortAsync(DocumentSort sort)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (!await PrepareNavigationAsync()) return;
        selectionRevision++; ClearSurface(); var style = ListStyle;
        selection.Clear(); selectionError = "";
        // Сохраняем подтверждённое намерение пользователя в порядке запросов; вытесненная загрузка не должна восстанавливать старую настройку.
        if (display is not null) display.SetProfile(display.Profile(style) with { Sort = sort });
        if (IsShared) await Shared!.SetSortAsync(sort); else if (IsSearch) await Search!.SetSortAsync(sort); else if (IsCatalog) await Catalog.SetSortAsync(sort); else await work.SetSortAsync(sort);
        Publish();
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Выбирает один узел дерева соответствующего источника, немедленно отменяя прежние операции общей области документа.</summary>
    public async Task SelectAsync(object node)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (node is not FolderNode and not SharedFolderNode { IsPlaceholder: false } and not SearchNavigationNode { IsPlaceholder: false }
            and not CatalogNavigationNode { IsPlaceholder: false } and not CatalogDocumentNode { IsPlaceholder: false }) return;
        if (!await PrepareNavigationAsync()) return;
        switch (node)
        {
            case SharedFolderNode shared when Shared is not null && !shared.IsPlaceholder:
                Switch(false, shared: true); Catalog.Cancel(); work.DeactivateReadContext();
                if (display is not null) Shared.ConfigureSort(display.Profile(shared.Folder?.Access == SharedFolderAccess.FullAccess ? DocumentListStyle.FullAccessWork : DocumentListStyle.SharedWork).Sort);
                await Shared.SelectAsync(shared); break;
            case SearchNavigationNode found when Search is not null && !found.IsPlaceholder:
                Switch(false, true); Catalog.Cancel(); work.DeactivateReadContext();
                if (display is not null) Search.ConfigureSort(display.Profile(found.QueryId is null ? DocumentListStyle.Found : DocumentListStyle.SavedQuery).Sort);
                await Search.SelectAsync(found, Catalog.Preferences?.CurrentOrganizationId); break;
            case FolderNode folder:
                Switch(false); Catalog.Cancel(); if (display is not null) work.ConfigureSort(display.Profile(folder.CanManageWork ? DocumentListStyle.Work : DocumentListStyle.SharedWork).Sort);
                await work.SelectFolderAsync(folder); break;
            case CatalogNavigationNode catalog when !catalog.IsPlaceholder:
                Switch(true); work.DeactivateReadContext();
                if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
                if (Catalog.Preferences is null) await Catalog.RefreshAsync();
                if (!closed && Catalog.CanNavigate) await Catalog.NavigateAsync(catalog.Item.Path); break;
            case CatalogDocumentNode pinned when !pinned.IsPlaceholder:
                Switch(true); work.DeactivateReadContext(); if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Document).Sort);
                await Catalog.SelectPinnedAsync(pinned); break;
        }
        Publish();
    }
    /// <summary>Загружает только одну раскрытую ветвь каталога; узлы-заполнители не считаются корнями архива.</summary>
    public async Task ExpandAsync(CatalogNavigationNode node)
    {
        if (closed || node.IsPlaceholder || node.Loaded || !expansions.Add(node.Item.Path)) return;
        var path = node.Item.Path;
        try
        {
            if (Catalog.Preferences is null) { await Catalog.RefreshAsync(); node = Catalog.Roots.FirstOrDefault() ?? node; }
            if (!closed && Catalog.CanNavigate) { await Catalog.ChildrenAsync(node); node.IsExpanded = true; }
        }
        finally { expansions.Remove(path); }
    }
    /// <summary>Направляет зафиксированный выбор текущей страницы; повторно используемые строки не могут перенаправить чтение или изменение.</summary>
    public async Task SelectDocumentsAsync(IReadOnlyList<ArchiveDocumentRow> rows)
    {
        if (closed || rows.Any(row => !Documents.Any(current => ReferenceEquals(current, row)))) return;
        if (!await PrepareNavigationAsync()) return;
        if (rows.Any(row => !Documents.Any(current => ReferenceEquals(current, row)))) return;
        try { selection.ReplaceVisible(Documents, rows); selectionError = ""; }
        catch (ArgumentException) { selectionError = "Можно выбрать не более 1000 документов одного списка. Снимите прежнее выделение или очистите его."; Publish(); return; }
        long revision = ++selectionRevision;
        linkCapability.Cancel(); HasDocumentLinks = false; Publish();
        if (IsWork) { await work.SelectDocumentsAsync(rows.Where(x => x.Work is not null).Select(x => x.Work!).ToArray(), selection.Count == 1); await LoadLinkCapabilityAsync(revision); return; }
        ClearSurface();
        if (rows.Count != 1 || selection.Count != 1) { if (IsShared) Shared!.ClearDocumentSelection(); else if (IsSearch) Search!.ClearDocumentSelection(); else Catalog.ClearDocumentSelection(); Publish(); return; }
        if (IsShared) await Shared!.SelectDocumentAsync(rows[0].DocumentId); else if (IsSearch) await Search!.SelectDocumentAsync(rows[0].DocumentId); else await Catalog.SelectDocumentAsync(rows[0].DocumentId);
        if (closed || revision != selectionRevision || IsWork || Details is not { } details || ReadContext is not { } context) return;
        await LoadSurfaceAsync(revision);
    }
    /// <summary>Обновляет только активный контекст; инициализация каталога остаётся явным действием через настройки.</summary>
    public async Task RefreshAsync()
    {
        if (IsExternalFile) { Publish(); return; }
        if (closed || Catalog.IsWriting || Search?.IsWriting == true) return;
        if (!await PrepareNavigationAsync()) return;
        var chosen = VisibleSelection; var oldRows = Documents;
        var previousContext = ReadContext;
        long revision = ++selectionRevision; ClearSurface();
        if (IsShared) { await Shared!.RefreshAsync(); await LoadSurfaceAsync(revision); }
        else if (IsSearch) { await Search!.RefreshAsync(); await LoadSurfaceAsync(revision); }
        else if (IsCatalog) { await Catalog.RefreshCurrentAsync(); await LoadSurfaceAsync(revision); }
        else await work.RefreshCurrentAsync();
        if (!IsShared && Shared?.Loaded == true) await Shared.RefreshAsync();
        if (revision == selectionRevision)
        {
            ReconcileSelection();
            if (selection.Count == 0 && chosen.Count == 1 && Equals(previousContext, ReadContext) && !IsBusy && Error.Length == 0)
                SelectSurvivingNeighbour(oldRows, chosen[0]);
            await RestoreSingleSelectionAsync();
        }
    }
    /// <summary>Возвращается по истории каталога в общей рабочей области, отменяя прежний контекст чтения Work.</summary>
    public async Task BackAsync()
    {
        if (closed || Search?.IsWriting == true || !Catalog.CanGoBack) return;
        if (!await PrepareNavigationAsync()) return;
        Switch(true); work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(Catalog.BackContext is DocumentNodeContext ? DocumentListStyle.Document : DocumentListStyle.Catalog).Sort);
        await Catalog.BackAsync(); Publish();
    }
    /// <summary>Завершает действие MenuList «Показать в каталоге»: подтверждает закрепление существующего поля и выбирает разрешённый корень.</summary>
    public async Task PinAndSelectAsync(int documentId)
    {
        if (closed || Search?.IsWriting == true || Catalog.IsBusy || Catalog.RequiresReconciliation) return;
        if (!await PrepareNavigationAsync()) return;
        await Catalog.PinAsync(documentId, true);
        if (!closed && !Catalog.RequiresReconciliation && Catalog.PinnedNodes.FirstOrDefault(x => x.DocumentId == documentId) is { } node) await SelectAsync(node);
    }
    /// <summary>Отображает подтверждённый результат настройки или записи контроллера без навигационного чтения, которое затёрло бы ошибку.</summary>
    private void ShowCatalogState() { if (closed || Catalog.IsWriting || Search?.IsWriting == true) return; Switch(true); work.DeactivateReadContext(); }
    /// <summary>Согласует уведомления через текущего владельца; неизменённые данные каталога сохраняют страницу, масштаб и область просмотра сообщения.</summary>
    /// <remarks>Main's notification consumer owns this Task and phase cancellation. The catalog's queue serializes
    /// authoritative reads; changed/revoked metadata clears media, while unchanged metadata refreshes only messages.
    /// No UDP hint is treated as a document snapshot or permission.</remarks>
    public async Task ReconcileExternalAsync(NotificationBatch batch, CancellationToken token)
    {
        if (IsExternalFile) return;
        if (closed || IsBusy || IsCardBusy || token.IsCancellationRequested) return;
        long revision = selectionRevision;
        if (IsWork) { await work.ReconcileExternalAsync(batch, token); if (Shared?.Loaded == true) await Shared.RefreshAsync(token); if (!token.IsCancellationRequested && revision == selectionRevision) ReconcileSelection(); await LoadLinkCapabilityAsync(revision, token); return; }
        var previous = Details; var context = ReadContext;
        if (IsShared) await Shared!.RefreshAsync(token); else if (IsSearch) await Search!.RefreshAsync(token); else await Catalog.RefreshCurrentAsync(token);
        if (closed || revision != selectionRevision || token.IsCancellationRequested || IsWork) return;
        ReconcileSelection();
        if (previous?.DocumentId != Details?.DocumentId || context != ReadContext) { ClearSurface(); await LoadSurfaceAsync(revision, token); }
        else if (Details is { } current && ReadContext is { } currentContext)
        {
            bool refreshImage = previous?.MainImageId != current.MainImageId || previous?.ModifiedAt != current.ModifiedAt || previous?.SavedAt != current.SavedAt ||
                batch.Notifications.Any(x => x.Kind == DatabaseNotificationKind.Document && x.DocumentId == current.DocumentId);
            await Task.WhenAll(work.Messages?.RefreshCurrentAsync(token) ?? Task.CompletedTask, LoadLinkCapabilityAsync(revision, token),
                refreshImage ? work.Preview?.RefreshContextAsync(currentContext, current, token) ?? Task.CompletedTask : Task.CompletedTask);
        }
    }
    /// <summary>Перелистывает общий DocGrid без переноса прежней карточки и предположений о принадлежности к работе.</summary>
    public async Task PageAsync(int direction)
    { if (closed || !await PrepareNavigationAsync()) return; long version = ++selectionRevision; ClearSurface(); if (IsShared) await Shared!.PageAsync(direction); else if (IsSearch) await Search!.PageAsync(direction); else if (IsCatalog) await Catalog.PageAsync(direction); else await work.ChangePageAsync(direction); if (!closed && version == selectionRevision && !IsBusy) await RestoreSingleSelectionAsync(); }
    /// <summary>Дополняет видимый список без ухода с текущего документа и очистки редактора.</summary>
    public Task LoadMoreAsync() => closed || IsExternalFile || IsBusy || !HasMore ? Task.CompletedTask :
        IsShared ? Shared!.LoadMoreAsync() : IsSearch ? Search!.LoadMoreAsync() : IsCatalog ? Catalog.LoadMoreAsync() : work.LoadMoreAsync();
    private Task RestoreSingleSelectionAsync() => selection.Count == 1 && VisibleSelection.Count == 1 ? SelectDocumentsAsync(VisibleSelection) : Task.CompletedTask;
    /// <summary>Сохраняет следующую видимую строку после удаления единственной выбранной; не читает карточку скрытого преемника.</summary>
    private void SelectSurvivingNeighbour(IReadOnlyList<ArchiveDocumentRow> previous, ArchiveDocumentRow removed)
    {
        int index = previous.ToList().FindIndex(x => x.AutomationId == removed.AutomationId);
        var candidates = previous.Skip(index + 1).Concat(previous.Take(Math.Max(0, index)).Reverse());
        var row = candidates.Select(old => Documents.FirstOrDefault(current => current.AutomationId == old.AutomationId)).FirstOrDefault(current => current is not null)
            ?? Documents.FirstOrDefault();
        if (row is not null) { selection.ReplaceVisible(Documents, [row]); Publish(); }
    }
    /// <summary>Отменяет текущие чтения владельца; запись каталога с неизвестным исходом остаётся заблокированной до сверки.</summary>
    public void Cancel() { if (IsShared) Shared!.Cancel(); else if (IsSearch) Search!.Cancel(); else if (IsCatalog) Catalog.Cancel(); else work.Cancel(); }
    /// <summary>Переключается в каталог с исходной подсказкой корня вне каталога либо с зафиксированным текущим путём каталога.</summary>
    public async Task GoToCatalogAsync(int? documentId = null, int? personId = null)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true || !await PrepareNavigationAsync()) return;
        var sourceHint = IsCatalog && !Catalog.IsDocumentNode ? Catalog.Path : CatalogPath.Root;
        Switch(true); long revision = selectionRevision; work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
        if (Catalog.Preferences is null) await Catalog.RefreshAsync();
        if (closed || revision != selectionRevision || !Catalog.CanNavigate) return;
        if (documentId is { } id) await Catalog.GoToDocumentAsync(id, personId, sourceHint);
        else await Catalog.NavigateAsync(CatalogPath.Root);
        Publish();
        if (revision == selectionRevision) AdoptCurrentDocument();
        await LoadSurfaceAsync(revision);
    }
    /// <summary>Проходит явный путь исходной системы через существующую защиту и полномочия каталога, без подмены источником Work.</summary>
    public async Task<bool> GoToCatalogPathAsync(CatalogPath path, CancellationToken token)
    {
        if (closed || Catalog.IsWriting || Search?.IsWriting == true || !await PrepareNavigationAsync(token)) return false;
        Switch(true); long revision = selectionRevision; work.DeactivateReadContext();
        if (display is not null) Catalog.ConfigureSort(display.Profile(DocumentListStyle.Catalog).Sort);
        if (Catalog.Preferences is null) await Catalog.RefreshAsync();
        token.ThrowIfCancellationRequested();
        if (closed || revision != selectionRevision || !Catalog.CanNavigate) return false;
        await Catalog.NavigateAsync(path); Publish();
        token.ThrowIfCancellationRequested();
        if (closed || revision != selectionRevision || Catalog.Path != path || !Catalog.CanNavigate) return false;
        AdoptCurrentDocument(); await LoadSurfaceAsync(revision, token); return true;
    }

    /// <summary>Начинает загрузку содержимого только для текущего подтверждённого типизированного контекста метаданных; каждый поставщик повторно проверяет доступ.</summary>
    private async Task LoadSurfaceAsync(long revision, CancellationToken cancellationToken = default)
    {
        if (!closed && !cancellationToken.IsCancellationRequested && revision == selectionRevision && !IsWork && Details is { } details && ReadContext is { } context)
        {
            Task Image() => work.Preview?.SelectContextAsync(context, details, cancellationToken) ?? Task.CompletedTask;
            Task Messages() => work.Messages?.SelectContextAsync(context, details.DocumentId, cancellationToken) ?? Task.CompletedTask;
            bool Current() => !closed && !cancellationToken.IsCancellationRequested && revision == selectionRevision && !IsWork && ReadContext == context && Details?.DocumentId == details.DocumentId;
            Task Content() => work.Preview is { } viewport ? viewport.RunContentSelectionAsync(Image, Messages, Current) : Messages();
            await Task.WhenAll(Content(), LoadLinkCapabilityAsync(revision, cancellationToken));
        }
    }
    private void Switch(bool catalog, bool search = false, bool shared = false) { IsExternalFile = false; ClearExternalFileSelection(); selectionRevision++; selection.Clear(); selectionError = ""; ClearSurface(); if (!search) Search?.Cancel(); if (!shared) Shared?.Cancel(); IsCatalog = catalog; IsSearch = search; IsShared = shared; workPage = null; catalogPage = null; searchPage = null; sharedPage = null; Publish(); }
    private void ClearSurface() { linkCapability.Cancel(); HasDocumentLinks = false; work.ReadMarks?.CancelAutomatic(); work.Preview?.Clear(); work.Messages?.Clear(); }
    /// <summary>Небольшое чтение наличия выполняется независимо от содержимого; отмена и проверка версии отбрасывают результаты повторно использованных карточек.</summary>
    private Task LoadLinkCapabilityAsync(long revision, CancellationToken cancellationToken = default)
    {
        if (closed || revision != selectionRevision || Details is not { } details || ReadContext is not { } context) return Task.CompletedTask;
        return linkCapability.RunAsync(token => Catalog.HasDirectLinksAsync(context, details.DocumentId, token),
            value => { if (revision == selectionRevision) { HasDocumentLinks = value; Publish(); } },
            _ => { HasDocumentLinks = false; Publish(); }, _ => { }, cancellationToken);
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Publish();
    private void ReadMarksChanged(object? sender, PropertyChangedEventArgs args) { if (!closed && work.ReadMarks?.IsBusy == false) ReconcileSelection(); }
    /// <summary>Завершает явно подтверждённую проверку сохранённого запроса и обновляет область выбранного документа.</summary>
    public async Task ConfirmSearchAsync() { if (closed || !IsSearch || Search is null || !await PrepareNavigationAsync()) return; long version = ++selectionRevision; ClearSurface(); await Search.ConfirmAsync(); await LoadSurfaceAsync(version); }
    /// <summary>Успешный поиск открывает сохранённый корень Found оператора в общей таблице.</summary>
    public Task ShowFoundAsync(int employeeId) => Search?.Roots.FirstOrDefault(x => x.EmployeeId == employeeId) is { } root ? SelectAsync(root) : Task.CompletedTask;
    /// <summary>Очищает зафиксированную область документа перед удалением одной собственной записи Found; сохранённый запрос не изменяется.</summary>
    public async Task RemoveFoundAsync(int documentId)
    {
        if (closed || !IsSearch || Search?.CanRemove != true || Documents.All(x => x.DocumentId != documentId)) return;
        if (!await PrepareNavigationAsync()) return;
        selectionRevision++; ClearSurface(); await Search.RemoveAsync(documentId); ReconcileSelection();
    }
    /// <summary>Согласует завершённое обновление из достоверного источника; не обходит проверки чтением сохранённых идентификаторов вне страницы.</summary>
    public void ReconcileSelection() { selection.Reconcile(Documents); selectionError = ""; Publish(); }
    /// <summary>Принимает выбранную контроллером видимую карточку после явной навигации или отправки с переходом, без проверки идентификаторов вне страницы.</summary>
    /// <remarks>Main calls this after observing the owning action; an unavailable card clears the selection.
    /// It changes selection state only. Metadata/media were already loaded through their authorized source.</remarks>
    public void AdoptCurrentDocument()
    {
        if (closed) return;
        var row = Details is { } card ? Documents.FirstOrDefault(x => x.DocumentId == card.DocumentId) : null;
        selection.Clear(); if (row is not null) selection.ReplaceVisible(Documents, [row]); selectionError = ""; Publish();
    }
    /// <summary>Публикует нейтральное состояние; проверка ссылок страниц предотвращает сброс выбора при посторонних уведомлениях о занятости и ходе работы.</summary>
    private void Publish()
    {
        if (IsApplyingState) return;
        IsApplyingState = true;
        try
        {
            Search?.SetOwners(work.Folders);
            if (!ReferenceEquals(sharedRoots, Shared?.Roots) || !ReferenceEquals(searchRoots, Search?.Roots) || !ReferenceEquals(workRoots, work.Folders) || !ReferenceEquals(catalogRoots, Catalog.Roots) || !ReferenceEquals(pinnedRoots, Catalog.PinnedNodes))
            {
                sharedRoots = Shared?.Roots; searchRoots = Search?.Roots; workRoots = work.Folders; catalogRoots = Catalog.Roots; pinnedRoots = Catalog.PinnedNodes; Folders.Clear();
                foreach (var node in work.Folders) Folders.Add(node); if (Search is not null) foreach (var node in Search.Roots) Folders.Add(node); foreach (var node in Catalog.PinnedNodes) Folders.Add(node); foreach (var node in Catalog.Roots) Folders.Add(node);
                foreach (var node in externalRoots) Folders.Add(node);
                foreach (var node in fileRoots) Folders.Add(node);
            }
            if (IsShared && !ReferenceEquals(sharedPage, Shared!.Documents)) { Documents = ProjectRows(sharedPage, Shared.Documents, ArchiveDocumentRow.FromShared); sharedPage = Shared.Documents; }
            else if (IsSearch && !ReferenceEquals(searchPage, Search!.Documents)) { Documents = ProjectRows(searchPage, Search.Documents, ArchiveDocumentRow.From); searchPage = Search.Documents; }
            else if (IsCatalog && !ReferenceEquals(catalogPage, Catalog.Documents)) { Documents = ProjectRows(catalogPage, Catalog.Documents, ArchiveDocumentRow.From); catalogPage = Catalog.Documents; }
            else if (IsWork && !ReferenceEquals(workPage, work.Documents)) { Documents = ProjectRows(workPage, work.Documents, ArchiveDocumentRow.From); workPage = work.Documents; }
            selection.SetContext(ReadContext, Sort); selection.ObservePage(Documents);
            PropertyChanged?.Invoke(this, new(null));
        }
        finally { IsApplyingState = false; }
    }
    private IReadOnlyList<ArchiveDocumentRow> ProjectRows<T>(IReadOnlyList<T>? previous, IReadOnlyList<T> next, Func<T, ArchiveDocumentRow> project) where T : class
    {
        bool append = previous is not null && previous.Count == Documents.Count && next.Count >= previous.Count;
        for (int i = 0; append && i < previous!.Count; i++) append = ReferenceEquals(previous[i],next[i]);
        return append ? Documents.Concat(next.Skip(previous!.Count).Select(project)).ToArray() : next.Select(project).ToArray();
    }
    /// <summary>Ожидает завершения очереди каталога до освобождения хранилища стенда; временем жизни работы и содержимого управляет ArchiveViewModel.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; await CloseNavigationAsync(); selectionRevision++; selection.Clear(); work.PropertyChanged -= Changed; Catalog.PropertyChanged -= Changed; if (work.ReadMarks is { } marks) marks.PropertyChanged -= ReadMarksChanged; if (Shared is not null) { Shared.PropertyChanged -= Changed; await Shared.DisposeAsync(); } if (Search is not null) { Search.PropertyChanged -= Changed; await Search.DisposeAsync(); } await linkCapability.DisposeAsync(); await Catalog.DisposeAsync(); }
}
