using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Независимый от среды элемент дерева с отложенной загрузкой; для раскрытого узла хранится только одна ограниченная порция непосредственных потомков.</summary>
public sealed class CatalogNavigationNode(CatalogNode item) : INotifyPropertyChanged
{
    private bool expanded, selected;
    /// <summary>Узлы каталога не имеют счётчиков непрочитанного рабочей папки; состояние прочтения строк независимо.</summary>
    public bool HasUnread => false;
    /// <summary>Независимое от среды состояние раскрытия общего дерева прежнего приложения.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; PropertyChanged?.Invoke(this, new(nameof(IsExpanded))); } }
    /// <summary>Восстановленное контроллером выделение, отличное от подсказки раскрытия пустого узла.</summary>
    public bool IsSelected { get => selected; internal set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
    /// <summary>Устойчивый идентификатор каталога и название с сервера.</summary>
    public CatalogNode Item { get; } = item;
    /// <summary>Только загруженные непосредственные потомки; представление показывает заполнитель для ещё не загруженного раскрываемого узла.</summary>
    public ObservableCollection<CatalogNavigationNode> Children { get; } = item.HasChildren
        ? [new(new(CatalogPath.Root, "Раскрыть ветку…", CatalogNodeKind.Type, false)) { IsPlaceholder = true }] : [];
    /// <summary>Подсказка раскрытия только для представления; не передаётся как путь каталога или запрос разрешения.</summary>
    public bool IsPlaceholder { get; private init; }
    /// <summary>Название для виртуализируемого контейнера дерева с привязкой данных.</summary>
    public string Caption => Item.Caption;
    /// <summary>Устойчивый селектор UI Automation в своей области, отличный от временных подсказок раскрытия.</summary>
    public string AutomationId => IsPlaceholder ? "Catalog.Placeholder" : "Catalog.Node." + Item.Path.Value;
    /// <summary>Признак успешной загрузки текущей порции непосредственных потомков.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Смещение порции непосредственных потомков, независимое от списка документов.</summary>
    public int Offset { get; private set; }
    /// <summary>Признак наличия дополнительных потомков на сервере.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Обновляет только подтверждённую порцию, сохраняя идентификатор родителя.</summary>
    internal void Apply(CatalogNodePage page, int offset)
    { Children.Clear(); foreach (var child in page.Items) Children.Add(new(child)); Loaded = true; Offset = offset; HasMore = page.HasMore; PropertyChanged?.Invoke(this, new(null)); }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

}

/// <summary>Контроллер MVVM с одной ограниченной асинхронной очередью контекста, навигации и изменений.</summary>
/// <remarks>View calls on its presentation context and awaits every Task. A newer read cancels/replaces an older
/// read and invalidates late completion. Writes are never superseded/retried: they block duplicate commands and
/// require explicit refresh after unknown outcomes. Capacity is one pending request plus one consumer;
/// closing cancels/drains both. Tree visuals/SQL/file access do not belong here.</remarks>
public sealed partial class CatalogViewModel(CatalogBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private sealed record Operation(long Version, bool Write, Func<CancellationToken, Task> Action, TaskCompletionSource Completion);
    private readonly Channel<Operation> queue = Channel.CreateBounded<Operation>(new BoundedChannelOptions(1) { SingleReader = false, SingleWriter = true, FullMode = BoundedChannelFullMode.Wait });
    private readonly CancellationTokenSource lifetime = new();
    private CancellationTokenSource? current;
    private Task? consumer, disposal;
    private long revision;
    private bool closed, writing;
    private CatalogShareRequest? confirmation;
    private CatalogPath selectionTarget = CatalogPath.Root;
    private readonly Stack<DocumentReadContext> back = [];
    private string? organizationCaption;
    private string RootCaption => "Архив" + (Preferences?.CurrentOrganizationId is > 0 && !string.IsNullOrEmpty(organizationCaption) ? " " + organizationCaption : "");
    /// <summary>Порядок всего списка документов; каталоги дерева сохраняют собственный исходный порядок.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Подготавливает целевой стиль Catalog/Document перед переходом; очередь делает прежние чтения недействительными.</summary>
    public void ConfigureSort(DocumentSort sort) { ArgumentNullException.ThrowIfNull(sort); Sort = sort; }
    /// <summary>Сбрасывает выделение и последовательно ставит чтение первой порции в собственную очередь каталога.</summary>
    public Task SetSortAsync(DocumentSort sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        if (closed || writing || Sort.Equals(sort)) return Task.CompletedTask;
        Sort = sort; Details = null; LinkedDocuments = []; Documents = []; Changed();
        return Submit(false, token => nodeContext is { } context ? LoadNodePageAsync(context, 0, token) : LoadPathAsync(Path, 0, false, token));
    }
    /// <summary>Существующие серверные настройки, которые не заменяются значениями по умолчанию неявно.</summary>
    public CatalogPreferences? Preferences { get; private set; }
    /// <summary>Исполняющий оператор, отличный от лица текущей организации или пути.</summary>
    public int? EmployeeId { get; private set; }
    /// <summary>Корень создаётся только при первом открытии каталога.</summary>
    public IReadOnlyList<CatalogNavigationNode> Roots { get; private set; } = [new(new(CatalogPath.Root, "Архив", CatalogNodeKind.Type, true))];
    /// <summary>Текущий путь каталога; изменение выделения сбрасывает порцию документов.</summary>
    public CatalogPath Path { get; private set; } = CatalogPath.Root;
    /// <summary>Только текущая ограниченная порция документов.</summary>
    public IReadOnlyList<CatalogDocument> Documents { get; private set; } = [];
    /// <summary>Разрешённые метаданные выделенного документа, загружаемые отдельно без принадлежности к рабочим папкам и отметок прочтения.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Текущая порция прямых связей, загружаемая только при явном переходе к основаниям или результатам.</summary>
    public IReadOnlyList<CatalogDocument> LinkedDocuments { get; private set; } = [];
    /// <summary>Текущее смещение списка.</summary>
    public int Offset { get; private set; }
    /// <summary>Возможность перехода к следующей порции документов.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Наличие выполняемой или ожидающей команды очереди, завершение которой наблюдается.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Принятое изменение исключительно владеет контекстом до получения подтверждения или ошибки.</summary>
    public bool IsWriting => writing;
    /// <summary>Запись могла завершиться; перед новым изменением требуется обновление.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Безопасные для показа сведения о ходе работы, ошибке и восстановлении.</summary>
    public string Status { get; private set; } = "Откройте каталог.";
    /// <summary>Явно подтвердить можно только зафиксированные путь, настройки и получателя.</summary>
    public bool CanConfirmShare => confirmation is not null && !IsBusy && !RequiresReconciliation && !closed;
    /// <summary>История возврата хранит не более 128 явных контекстов, без содержимого документов.</summary>
    public bool CanGoBack => back.Count > 0 && !writing;
    /// <summary>Навигация чтения может заменить активное чтение; запись владеет контекстом до завершения.</summary>
    public bool CanNavigate => !writing && !closed && Preferences is not null;
    /// <summary>Создаёт отдельное подменю лиц; его представление независимо от навигации владеет отменой, задачами Task и освобождением ресурсов.</summary>
    public DocumentPeopleViewModel CreatePeopleViewModel(DocumentReadContext context, int documentId)
    { ObjectDisposedException.ThrowIf(closed, this); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); return new(browser, context, documentId); }
    /// <summary>Создаёт отдельное всплывающее окно исходных связей; его представление владеет очередью чтений и дожидается её завершения при закрытии.</summary>
    public DocumentLinkPopupViewModel CreateLinkPopup(DocumentReadContext context, int documentId, DocumentLinkViewPreferences? preferences = null)
    { ObjectDisposedException.ThrowIf(closed, this); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); return new(browser, context, documentId, preferences ?? LinkDisplayPreferences); }
    /// <summary>Доступность команды панели только для чтения; общее рабочее пространство владеет отдельным местом отмены и ожидает возвращённый Task.</summary>
    public Task<bool> HasDirectLinksAsync(DocumentReadContext context, int documentId, CancellationToken token) => browser.HasDirectLinksAsync(context, documentId, token);
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Инициализирует сеанс поставщика при запуске приложения без загрузки страниц каталога и визуальных элементов.</summary>
    /// <remarks>The shared startup owner awaits this queue operation before work/notification initialization.
    /// SQL preserves original initial settings/default/activity effects; later catalog refresh only reloads them.</remarks>
    public Task InitializeSessionAsync() => Submit(false, async token =>
    {
        var session = await browser.SessionAsync(token); token.ThrowIfCancellationRequested();
        EmployeeId = session?.EmployeeId; Preferences = session?.Preferences; organizationCaption = session?.CurrentOrganizationCaption;
        Status = session is null ? "Текущий сотрудник не определён." : Preferences is null ? "Настройки каталога недоступны." : "Настройки каталога загружены.";
    });
    /// <summary>Читает достоверные настройки и сбрасывает отложенную навигацию после ошибок или смены контекста.</summary>
    public Task RefreshAsync() => Submit(false, async token =>
    {
        var session = await browser.SessionAsync(token); token.ThrowIfCancellationRequested();
        EmployeeId = session?.EmployeeId; Preferences = session?.Preferences; organizationCaption = session?.CurrentOrganizationCaption; confirmation = null; back.Clear(); Path = selectionTarget = CatalogPath.Root;
        Documents = []; LinkedDocuments = []; Details = null; Offset = 0; HasMore = false; RequiresReconciliation = false;
        nodeContext = null; ClearPinnedSelection(); await ReloadPinsAsync(token);
        Roots = session is null ? [] : [new(new(CatalogPath.Root, RootCaption, CatalogNodeKind.Type, session.Preferences is not null && session.Preferences.Order.Length > 0)) { IsSelected = true }];
        Status = session is null ? "Текущий сотрудник не определён." : Preferences is null ? "Выберите доступную организацию и сохраните настройки каталога." : "Выберите ветку архива.";
        if (Preferences is { } prefs) { var page = await browser.DocumentsAsync(Path, prefs, new(sort: Sort), token); token.ThrowIfCancellationRequested(); Documents = page.Items; HasMore = page.HasMore; if (page.ReachedOriginalLimit) Status += " Достигнут исходный лимит списка: уточните фильтры каталога."; }
    });
    /// <summary>Загружает одну порцию непосредственных потомков; раскрытие узла не загружает потомков глубже.</summary>
    public Task ChildrenAsync(CatalogNavigationNode node, int offset = 0) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs || !Contains(node)) return;
        // Существующие раскрытые узлы ограничены; обновление освобождает ветви до принятия избыточного состояния навигации.
        if (Flatten(Roots).Take(5001).Count() - Flatten(node.Children).Count() + 100 > 5000) throw new InvalidOperationException("Обновите дерево: достигнут лимит загруженных узлов.");
        var page = await browser.ChildrenAsync(node.Item.Path, prefs, new(offset), token); token.ThrowIfCancellationRequested(); node.Apply(page, offset); Status = "Ветка каталога загружена.";
        // Раскрытие дерева может вытеснить чтение выбора того же узла. Завершаем обе части
        // через эту очередь, пока узел остаётся выбранной пользователем целью.
        if (selectionTarget == node.Item.Path) await LoadPathAsync(node.Item.Path, 0, true, token);
    });
    /// <summary>Меняет сгруппированный контекст, не перенося строки и карточку прежней папки.</summary>
    public Task SelectAsync(CatalogNavigationNode node) => node.IsPlaceholder ? Task.CompletedTask : NavigateAsync(node.Item.Path);
    /// <summary>Восстанавливает явно типизированный путь; доступ к данным по-прежнему определяется серверной проверкой прав и фильтров.</summary>
    public Task NavigateAsync(CatalogPath path)
    { if (writing || closed) return Task.CompletedTask; selectionTarget = path; pinnedSelectionTarget = null; Details = null; LinkedDocuments = []; Documents = []; Changed(); return Submit(false, token => LoadPathAsync(path, 0, true, token)); }
    private async Task LoadPathAsync(CatalogPath path, int offset, bool remember, CancellationToken token)
    {
        if (Preferences is not { } prefs) return;
        var page = await browser.DocumentsAsync(path, prefs, new(offset, sort: Sort), token); token.ThrowIfCancellationRequested();
        if (remember && (nodeContext is not null || Path != path) && ReadContext is { } previous) Remember(previous);
        Path = path; Documents = page.Items; Offset = offset; HasMore = page.HasMore; Details = null; LinkedDocuments = []; confirmation = null;
        nodeContext = null; foreach (var pinned in PinnedNodes.SelectMany(x => x.Children.Prepend(x))) pinned.IsSelected = false;
        foreach (var node in Flatten(Roots)) node.IsSelected = node.Item.Path == path;
        Status = Documents.Count == 0 ? "В этом контексте документов нет." : $"Документы: {Offset + 1}–{Offset + Documents.Count}.";
        if (page.ReachedOriginalLimit) Status += " Достигнут исходный лимит списка: уточните фильтры каталога.";
    }
    /// <summary>Следующая явная цель истории, используемая рабочим пространством для подготовки стиля до чтения.</summary>
    public DocumentReadContext? BackContext => back.TryPeek(out var context) ? context : null;
    /// <summary>Возвращается к предыдущему явному контексту без записи настроек.</summary>
    public Task BackAsync() => Submit(false, async token =>
    {
        if (!back.TryPeek(out var context)) return;
        if (context is CatalogDocumentContext catalog)
        {
            if (catalog.Preferences != Preferences) { Status = "Настройки изменились. Обновите каталог."; return; }
            var route = await browser.RouteAsync(catalog.Path, catalog.Preferences, token); token.ThrowIfCancellationRequested();
            if (!await RestoreRouteAsync(route, catalog.Preferences, token)) return;
            selectionTarget = catalog.Path; pinnedSelectionTarget = null; await LoadPathAsync(catalog.Path, 0, false, token);
        }
        else if (context is DocumentNodeContext node) { pinnedSelectionTarget = node; await LoadNodePageAsync(node, 0, token); }
        back.Pop();
    });
    /// <summary>Хранит последние 128 явных контекстов без содержимого документов и рекурсивного графа.</summary>
    private void Remember(DocumentReadContext context)
    { if (back.Count == 128) { var latest = back.Take(127).Reverse().ToArray(); back.Clear(); foreach (var item in latest) back.Push(item); } back.Push(context); }
    /// <summary>Запрашивает следующую ограниченную порцию документов, сохраняя идентичность пути.</summary>
    public Task PageAsync(int direction) => direction is -1 or 1 ? Submit(false, token => nodeContext is { } node
        ? LoadNodePageAsync(node, direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset, token)
        : LoadPathAsync(Path, direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset, false, token)) : Task.CompletedTask;
    /// <summary>Добавляет одну порцию в серверном порядке; смена пути или выделения отменяет эту запись очереди.</summary>
    public Task LoadMoreAsync()
    {
        if (closed || IsBusy || !HasMore || Preferences is not { } prefs) return Task.CompletedTask;
        int next = checked(Offset + 100); var path = Path; var node = nodeContext; var request = new PageRequest(next, sort: Sort);
        return Submit(false, async token =>
        {
            CatalogDocumentPage page;
            if (node is not null)
            {
                var root = await browser.NodeDetailsAsync(node, node.RootDocumentId, token); token.ThrowIfCancellationRequested();
                if (root is null) { Documents = []; HasMore = false; Details = null; LinkedDocuments = []; Status = "Закреплённый документ больше недоступен."; return; }
                page = await browser.LinkedAsync(node.RootDocumentId, node.Direction, request, token);
            }
            else page = await browser.DocumentsAsync(path, prefs, request, token);
            token.ThrowIfCancellationRequested();
            Documents = Documents.Concat(page.Items).DistinctBy(row => row.DocumentId).ToArray();
            Offset = next; HasMore = page.HasMore; Status = $"Документы: {Documents.Count}.";
            if (page.ReachedOriginalLimit) Status += " Достигнут исходный лимит списка: уточните фильтры каталога.";
        });
    }
    /// <summary>Загружает только выделенную строку текущей порции; повторно используемая или устаревшая строка не даёт права читать метаданные.</summary>
    public Task SelectDocumentAsync(int id) => Submit(false, async token =>
    {
        if (!Documents.Any(x => x.DocumentId == id)) return;
        var details = nodeContext is { } node ? await browser.NodeDetailsAsync(node, id, token)
            : Preferences is { } prefs ? await browser.DetailsAsync(id, Path, prefs, token) : null;
        token.ThrowIfCancellationRequested(); Details = details; LinkedDocuments = [];
        if (details is null) Status = "Документ больше не доступен в этом контексте.";
    });
    /// <summary>Сбрасывает выбранные метаданные каталога, когда в общей таблице выделено ноль или несколько строк.</summary>
    public void ClearDocumentSelection() { if (writing) return; current?.Cancel(); Details = null; LinkedDocuments = []; Changed(); }
    /// <summary>Разрешает переданную подсказку каталога исходной операцией и принимает только проверенное изменение настроек.</summary>
    public Task GoToDocumentAsync(int id, int? person = null, CatalogPath? sourceCatalogHint = null) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs) return;
        var preferred = person is { } value && prefs.Order.Contains('L') ? CatalogPath.Root.With(CatalogAxis.Person, value) : sourceCatalogHint ?? Path;
        var resolved = await browser.ResolveAsync(id, preferred, prefs, token);
        await ApplyResolvedDocumentAsync(id, resolved, prefs, token);
    });
    /// <summary>Исходный переход возврата или сохранения с явно зафиксированным исходным контекстом, без предположений о префиксе вне каталога.</summary>
    public Task GoToOriginalDocumentAsync(int id, CatalogResolutionHint hint) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs) return;
        var resolved = await browser.ResolveOriginalAsync(id, hint, prefs, token);
        await ApplyResolvedDocumentAsync(id, resolved, prefs, token);
    });
    /// <summary>Публикует только актуальный маршрут и карточку, сохраняя проверенное подтверждение настроек даже при поздней отмене перехода.</summary>
    private async Task ApplyResolvedDocumentAsync(int id, CatalogResolution resolved, CatalogPreferences prefs, CancellationToken token)
    {
        if (resolved.ReconciledSession is { } session) AdoptResolvedSession(session);
        token.ThrowIfCancellationRequested();
        prefs = Preferences ?? prefs;
        if (resolved.Path is null) { Status = resolved.Reason ?? "Контекст недоступен."; return; }
        if (resolved.Route is { } route && !await RestoreRouteAsync(route, prefs, token)) return;
        selectionTarget = resolved.Path; pinnedSelectionTarget = null; await LoadPathAsync(resolved.Path, 0, true, token);
        // Определённая строка может находиться за первой страницей. Читаем разрешённую карточку независимо от присутствия в области просмотра.
        var details = await browser.DetailsAsync(id, Path, prefs, token); token.ThrowIfCancellationRequested(); Details = details;
    }
    /// <summary>Принимает независимо проверенное изменение исходных серверных настроек до публикации пути и карточки в новом контексте.</summary>
    private void AdoptResolvedSession(CatalogSession session)
    {
        if (session.EmployeeId != EmployeeId || session.Preferences is not { } preferences) throw new CatalogAccessException(Guid.NewGuid(), true);
        Preferences = preferences; organizationCaption = session.CurrentOrganizationCaption; back.Clear(); confirmation = null;
        Documents = []; Details = null; LinkedDocuments = []; Offset = 0; HasMore = false; nodeContext = null; ClearPinnedSelection();
        Path = selectionTarget = CatalogPath.Root; pinnedSelectionTarget = null;
        Roots = [new(new(CatalogPath.Root, RootCaption, CatalogNodeKind.Type, preferences.Order.Length > 0)) { IsSelected = true }];
        RequiresReconciliation = false;
    }
    /// <summary>Раскрывает только предков маршрута и ищет одну ограниченную порцию потомков; при отсутствии узлов сохраняется ближайший допустимый контекст.</summary>
    private async Task<bool> RestoreRouteAsync(IReadOnlyList<CatalogPath> route, CatalogPreferences prefs, CancellationToken token)
    {
        var parent = Roots.SingleOrDefault(x => x.Item.Path == CatalogPath.Root); if (parent is null) return false;
        foreach (var path in route.Skip(1))
        {
            var child = parent.Children.FirstOrDefault(x => !x.IsPlaceholder && x.Item.Path == path);
            if (child is null)
            {
                int? offset = await browser.LocateChildAsync(parent.Item.Path, path, prefs, token); token.ThrowIfCancellationRequested();
                if (offset is null)
                { selectionTarget = parent.Item.Path; await LoadPathAsync(parent.Item.Path, 0, true, token); Status = "Ветка больше недоступна. Выбран ближайший доступный контекст."; return false; }
                if (Flatten(Roots).Take(5001).Count() - Flatten(parent.Children).Count() + 100 > 5000) throw new InvalidOperationException("Обновите дерево: достигнут лимит загруженных узлов.");
                var page = await browser.ChildrenAsync(parent.Item.Path, prefs, new(offset.Value), token); token.ThrowIfCancellationRequested(); parent.Apply(page, offset.Value);
                child = parent.Children.FirstOrDefault(x => x.Item.Path == path);
                if (child is null) { Status = "Состав ветки изменился. Обновите каталог."; return false; }
            }
            parent.IsExpanded = true; parent = child;
        }
        return true;
    }
    /// <summary>Загружает один уровень прямых оснований или результатов; возврат к посещённому документу явный, без рекурсии.</summary>
    public Task LinksAsync(CatalogLinkDirection direction) => Submit(false, async token =>
    { if (Details is { } details) { var page = await browser.LinkedAsync(details.DocumentId, direction, new(), token); token.ThrowIfCancellationRequested(); LinkedDocuments = page.Items; Status = page.HasMore ? "Первые 100 связей; выберите документ для перехода." : "Связи документа загружены."; } });
    /// <summary>Явная инициализация или смена настроек с зафиксированной проверкой CAS; после неразрешённых ошибок запись запрещена.</summary>
    public Task SavePreferencesAsync(CatalogPreferences value) => SavePreferencesAsync(value, Preferences);
    /// <summary>Использует снимок при открытии окна настроек, даже если последующее чтение изменило локальные настройки.</summary>
    public Task SavePreferencesAsync(CatalogPreferences value, CatalogPreferences? expected) => Submit(true, async token =>
    {
        if (RequiresReconciliation) return; RequiresReconciliation = true;
        var receipt = await browser.SavePreferencesAsync(value, expected, token);
        if (receipt.Outcome != CatalogWriteOutcome.Completed) { RequiresReconciliation = false; Status = Describe(receipt.Outcome); return; }
        Preferences = value; Path = selectionTarget = CatalogPath.Root; back.Clear(); Documents = []; Details = null; LinkedDocuments = []; nodeContext = null; ClearPinnedSelection();
        var session = await browser.SessionAsync(token); token.ThrowIfCancellationRequested();
        if (session is null || session.EmployeeId != EmployeeId || session.Preferences != value) throw new InvalidOperationException("Catalog settings changed after the confirmed write.");
        organizationCaption = session.CurrentOrganizationCaption;
        await ReloadPinsAsync(token);
        Roots = [new(new(CatalogPath.Root, RootCaption, CatalogNodeKind.Type, value.Order.Length > 0)) { IsSelected = true }];
        var page = await browser.DocumentsAsync(Path, value, new(sort: Sort), token); token.ThrowIfCancellationRequested(); Documents = page.Items; HasMore = page.HasMore; Offset = 0;
        RequiresReconciliation = false; Status = "Настройки каталога сохранены.";
        if (page.ReachedOriginalLimit) Status += " Достигнут исходный лимит списка: уточните фильтры каталога.";
    });
    /// <summary>Фиксирует отдельное подтверждение доступа к папке; правка или переход контекста делает его недействительным.</summary>
    public void RequestShare(int recipient)
        => RequestCapturedShare(new(Path, Preferences ?? new(null), recipient));
    /// <summary>Проверяет последовательный выбор единственного получателя в независимой модели представления, сохраняя зафиксированные папку и настройки.</summary>
    public int? RequestCapturedRecipient(CatalogPath path, CatalogPreferences preferences, string? selection)
    {
        if (!IdentityInput.TryParse(selection, 1, out var ids, out _)) return null;
        RequestCapturedShare(new(path, preferences, ids[0])); return CanConfirmShare ? ids[0] : null;
    }
    /// <summary>Отклоняет выбор получателя в отдельном окне, если за время его открытия изменились папка или настройки.</summary>
    public void RequestCapturedShare(CatalogShareRequest request)
    {
        confirmation = null;
        int recipient = request.RecipientId;
        if (IsBusy || RequiresReconciliation || nodeContext is not null || Preferences is not { } prefs || recipient <= 0 || Path.TypeId is null || Path.PersonId is null && prefs.CurrentOrganizationId is null) return;
        if (request.Path != Path || request.Preferences != prefs) { Status = "Папка или настройки изменились. Повторите выбор получателя."; Changed(); return; }
        confirmation = request; Status = $"Передать текущий состав папки {Path.Value} сотруднику {recipient}? Защищённые документы исключаются."; Changed();
    }
    /// <summary>Сбрасывает зафиксированные разрешения при правке получателя или отмене без выполнения записи.</summary>
    public void CancelShare() { confirmation = null; Changed(); }
    /// <summary>Выполняет только точный отдельно подтверждённый запрос; сервер повторно проверяет контекст и получателя.</summary>
    public Task ConfirmShareAsync()
    {
        if (!CanConfirmShare) return Task.CompletedTask; var request = confirmation!; confirmation = null;
        return Submit(true, async token => { RequiresReconciliation = true; var receipt = await browser.ShareAsync(request, token); RequiresReconciliation = false; Status = receipt.Outcome == CatalogWriteOutcome.Completed ? $"Права переданы: {receipt.ChangedCount}. Рабочие расположения не изменены." : Describe(receipt.Outcome); });
    }
    /// <summary>Отменяет текущее чтение или запись без повтора; изменение с неопределённым исходом остаётся заблокированным.</summary>
    public void Cancel() => current?.Cancel();
    private static string Describe(CatalogWriteOutcome outcome) => outcome switch
    { CatalogWriteOutcome.ContextChanged => "Настройки изменены другим сеансом. Обновите каталог и повторите подтверждение.", CatalogWriteOutcome.OrganizationDenied => "Организация недоступна текущему сотруднику.", CatalogWriteOutcome.RecipientMissing => "Получатель больше не доступен.", CatalogWriteOutcome.PathMissing => "Тип или лицо папки больше не существует.", _ => "Текущий сотрудник не определён." };
    private bool Contains(CatalogNavigationNode node) => Flatten(Roots).Any(x => ReferenceEquals(x, node));
    private static IEnumerable<CatalogNavigationNode> Flatten(IEnumerable<CatalogNavigationNode> nodes)
    { var pending = new Queue<CatalogNavigationNode>(nodes); var visited = new HashSet<CatalogNavigationNode>(); while (pending.TryDequeue(out var node)) if (!node.IsPlaceholder && visited.Add(node)) { yield return node; foreach (var child in node.Children) pending.Enqueue(child); } }
    /// <summary>Новое чтение заменяет одно ожидающее; запись сохраняет исключительное владение до наблюдаемого завершения.</summary>
    private Task Submit(bool write, Func<CancellationToken, Task> action)
    {
        if (closed || writing) return Task.CompletedTask;
        confirmation = null; current?.Cancel(); long version = ++revision;
        if (queue.Reader.TryRead(out var skipped)) skipped.Completion.TrySetResult();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new(version, write, action, completion))) throw new InvalidOperationException("Catalog queue capacity invariant.");
        IsBusy = true; writing = write; consumer ??= ConsumeAsync(); Changed(); return completion.Task;
    }
    /// <summary>Единственный потребитель в контексте представления наблюдает все отмены и ошибки и дожидается принятых задач Task при завершении.</summary>
    private async Task ConsumeAsync()
    {
        await foreach (var operation in queue.Reader.ReadAllAsync())
        {
            current = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
            try { await operation.Action(current.Token); }
            catch (OperationCanceledException) { if (operation.Version == revision) Status = RequiresReconciliation ? "Операция отменена. Обновите каталог: запись могла сохраниться." : "Загрузка отменена."; }
            catch (CatalogCapacityException error) { if (operation.Version == revision) { RequiresReconciliation |= error.MayHaveChangedSettings; Status = error.Message; } }
            catch (CatalogAccessException error) { if (operation.Version == revision) { RequiresReconciliation |= error.CommitOutcomeUnknown; Status = error.Message; } }
            catch (Exception) { if (operation.Version == revision) Status = RequiresReconciliation ? "Операция не завершена. Обновите каталог перед повтором записи." : "Не удалось загрузить каталог. Обновите контекст."; }
            finally { current.Dispose(); current = null; if (operation.Write) writing = false; if (!queue.Reader.TryPeek(out _)) IsBusy = false; Changed(); operation.Completion.TrySetResult(); }
        }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Отклоняет новые запросы и ожидает единственного потребителя перед освобождением ресурсов отмены.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    private async Task CloseAsync() { closed = true; revision++; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
