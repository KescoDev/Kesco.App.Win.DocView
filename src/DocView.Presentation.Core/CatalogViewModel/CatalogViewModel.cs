using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Threading.Channels;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Framework-neutral lazy tree item; only one bounded direct-child page is retained per expanded node.</summary>
public sealed class CatalogNavigationNode(CatalogNode item) : INotifyPropertyChanged
{
    private bool expanded, selected;
    /// <summary>Catalog nodes have no work-folder unread counters; their row read state is independent.</summary>
    public bool HasUnread => false;
    /// <summary>Portable expansion state used by the shared legacy tree.</summary>
    public bool IsExpanded { get => expanded; set { if (expanded == value) return; expanded = value; PropertyChanged?.Invoke(this, new(nameof(IsExpanded))); } }
    /// <summary>Controller-restored selection, distinct from a placeholder expansion hint.</summary>
    public bool IsSelected { get => selected; internal set { if (selected == value) return; selected = value; PropertyChanged?.Invoke(this, new(nameof(IsSelected))); } }
    /// <summary>Stable catalog identity and server caption.</summary>
    public CatalogNode Item { get; } = item;
    /// <summary>Only loaded direct children; the View uses a placeholder for an unloaded expandable node.</summary>
    public ObservableCollection<CatalogNavigationNode> Children { get; } = item.HasChildren
        ? [new(new(CatalogPath.Root, "Раскрыть ветку…", CatalogNodeKind.Type, false)) { IsPlaceholder = true }] : [];
    /// <summary>Presentation-only expansion hint; never submitted as a catalog path or permission request.</summary>
    public bool IsPlaceholder { get; private init; }
    /// <summary>Caption for a data-bound virtualized tree container.</summary>
    public string Caption => Item.Caption;
    /// <summary>Stable scoped UI Automation selector, distinct from temporary expansion hints.</summary>
    public string AutomationId => IsPlaceholder ? "Catalog.Placeholder" : "Catalog.Node." + Item.Path.Value;
    /// <summary>Whether the current direct page was successfully fetched.</summary>
    public bool Loaded { get; private set; }
    /// <summary>Direct page offset, independent of the document list.</summary>
    public int Offset { get; private set; }
    /// <summary>More children are available on the server.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Updates only a confirmed page, keeping its parent identity stable.</summary>
    internal void Apply(CatalogNodePage page, int offset)
    { Children.Clear(); foreach (var child in page.Items) Children.Add(new(child)); Loaded = true; Offset = offset; HasMore = page.HasMore; PropertyChanged?.Invoke(this, new(null)); }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;

}

/// <summary>B09 MVVM controller with one bounded asynchronous queue for context, navigation and mutations.</summary>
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
    /// <summary>Whole document-list ordering; tree directories retain their own source order.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Prepares target Catalog/Document style before navigation; the queue invalidates former reads.</summary>
    public void ConfigureSort(DocumentSort sort) { ArgumentNullException.ThrowIfNull(sort); Sort = sort; }
    /// <summary>Invalidates selection and serializes the new first-page read through the owned catalog queue.</summary>
    public Task SetSortAsync(DocumentSort sort)
    {
        ArgumentNullException.ThrowIfNull(sort);
        if (closed || writing || Sort.Equals(sort)) return Task.CompletedTask;
        Sort = sort; Details = null; LinkedDocuments = []; Documents = []; Changed();
        return Submit(false, token => nodeContext is { } context ? LoadNodePageAsync(context, 0, token) : LoadPathAsync(Path, 0, false, token));
    }
    /// <summary>Existing server preferences, not implicitly replaced by a default.</summary>
    public CatalogPreferences? Preferences { get; private set; }
    /// <summary>Executing operator, distinct from current organization/path person.</summary>
    public int? EmployeeId { get; private set; }
    /// <summary>Root is created only after the catalog is first opened.</summary>
    public IReadOnlyList<CatalogNavigationNode> Roots { get; private set; } = [new(new(CatalogPath.Root, "Архив", CatalogNodeKind.Type, true))];
    /// <summary>Current catalog path; selection changes reset the document page.</summary>
    public CatalogPath Path { get; private set; } = CatalogPath.Root;
    /// <summary>Only the current bounded document page.</summary>
    public IReadOnlyList<CatalogDocument> Documents { get; private set; } = [];
    /// <summary>Selected authorized metadata, loaded separately without work membership/read marks.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Current direct-link page, loaded only on explicit bases/results navigation.</summary>
    public IReadOnlyList<CatalogDocument> LinkedDocuments { get; private set; } = [];
    /// <summary>Current list offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Next document page capability.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Queue has an active or pending observed command.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>An accepted mutation exclusively owns context until its receipt/error is observed.</summary>
    public bool IsWriting => writing;
    /// <summary>Write may have committed; refresh is required before a new mutation.</summary>
    public bool RequiresReconciliation { get; private set; }
    /// <summary>Safe visible progress/error/recovery information.</summary>
    public string Status { get; private set; } = "Откройте каталог.";
    /// <summary>Only a captured path/preferences/recipient can be explicitly confirmed.</summary>
    public bool CanConfirmShare => confirmation is not null && !IsBusy && !RequiresReconciliation && !closed;
    /// <summary>Back navigation retains at most 128 explicit contexts, not cached document contents.</summary>
    public bool CanGoBack => back.Count > 0 && !writing;
    /// <summary>Read navigation may replace an active read; a write owns the context until completion.</summary>
    public bool CanNavigate => !writing && !closed && Preferences is not null;
    /// <summary>Creates a detached person submenu; its View owns cancellation, Tasks and disposal independently of navigation.</summary>
    public DocumentPeopleViewModel CreatePeopleViewModel(DocumentReadContext context, int documentId)
    { ObjectDisposedException.ThrowIf(closed, this); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); return new(browser, context, documentId); }
    /// <summary>Creates one detached source link popup; its View owns queued reads and drains it on dismissal.</summary>
    public DocumentLinkPopupViewModel CreateLinkPopup(DocumentReadContext context, int documentId, DocumentLinkViewPreferences? preferences = null)
    { ObjectDisposedException.ThrowIf(closed, this); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId); return new(browser, context, documentId, preferences ?? LinkDisplayPreferences); }
    /// <summary>Read-only toolbar capability; the shared workspace owns its separate cancellation slot and awaits the returned Task.</summary>
    public Task<bool> HasDirectLinksAsync(DocumentReadContext context, int documentId, CancellationToken token) => browser.HasDirectLinksAsync(context, documentId, token);
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Initializes the provider-owned session on application startup without loading catalog pages or visuals.</summary>
    /// <remarks>The shared startup owner awaits this queue operation before work/notification initialization.
    /// SQL preserves original initial settings/default/activity effects; later catalog refresh only reloads them.</remarks>
    public Task InitializeSessionAsync() => Submit(false, async token =>
    {
        var session = await browser.SessionAsync(token); token.ThrowIfCancellationRequested();
        EmployeeId = session?.EmployeeId; Preferences = session?.Preferences; organizationCaption = session?.CurrentOrganizationCaption;
        Status = session is null ? "Текущий сотрудник не определён." : Preferences is null ? "Настройки каталога недоступны." : "Настройки каталога загружены.";
    });
    /// <summary>Reads authoritative settings and resets lazy navigation after errors or context changes.</summary>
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
    /// <summary>Loads one direct child viewport; expanding a node never loads its descendants.</summary>
    public Task ChildrenAsync(CatalogNavigationNode node, int offset = 0) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs || !Contains(node)) return;
        // Existing expanded nodes are bounded; refresh releases branches before accepting excessive navigation state.
        if (Flatten(Roots).Take(5001).Count() - Flatten(node.Children).Count() + 100 > 5000) throw new InvalidOperationException("Обновите дерево: достигнут лимит загруженных узлов.");
        var page = await browser.ChildrenAsync(node.Item.Path, prefs, new(offset), token); token.ThrowIfCancellationRequested(); node.Apply(page, offset); Status = "Ветка каталога загружена.";
        // A tree expansion may supersede the same node's selection read. Finish both parts
        // through this queue when that node is still the user's selected target.
        if (selectionTarget == node.Item.Path) await LoadPathAsync(node.Item.Path, 0, true, token);
    });
    /// <summary>Changes grouped context without carrying rows/card from the previous folder.</summary>
    public Task SelectAsync(CatalogNavigationNode node) => node.IsPlaceholder ? Task.CompletedTask : NavigateAsync(node.Item.Path);
    /// <summary>Restores an explicit typed path; server authorization/filter checks still own its data.</summary>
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
    /// <summary>Next explicit history target, used by the workspace to prepare its display style before the read.</summary>
    public DocumentReadContext? BackContext => back.TryPeek(out var context) ? context : null;
    /// <summary>Returns to a previous explicit context without writing settings.</summary>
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
    /// <summary>Keeps the most recent 128 explicit contexts; caches no document content or recursive graph.</summary>
    private void Remember(DocumentReadContext context)
    { if (back.Count == 128) { var latest = back.Take(127).Reverse().ToArray(); back.Clear(); foreach (var item in latest) back.Push(item); } back.Push(context); }
    /// <summary>Requests another bounded document page, preserving path identity.</summary>
    public Task PageAsync(int direction) => direction is -1 or 1 ? Submit(false, token => nodeContext is { } node
        ? LoadNodePageAsync(node, direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset, token)
        : LoadPathAsync(Path, direction < 0 ? Math.Max(0, Offset - 100) : HasMore ? checked(Offset + 100) : Offset, false, token)) : Task.CompletedTask;
    /// <summary>Appends one server-ordered portion; changing path or selection cancels this queue entry.</summary>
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
    /// <summary>Loads only the selected current-page row; a recycled/stale row cannot authorize metadata access.</summary>
    public Task SelectDocumentAsync(int id) => Submit(false, async token =>
    {
        if (!Documents.Any(x => x.DocumentId == id)) return;
        var details = nodeContext is { } node ? await browser.NodeDetailsAsync(node, id, token)
            : Preferences is { } prefs ? await browser.DetailsAsync(id, Path, prefs, token) : null;
        token.ThrowIfCancellationRequested(); Details = details; LinkedDocuments = [];
        if (details is null) Status = "Документ больше не доступен в этом контексте.";
    });
    /// <summary>Clears the catalog metadata selection when the shared grid has zero or multiple selected rows.</summary>
    public void ClearDocumentSelection() { if (writing) return; current?.Cancel(); Details = null; LinkedDocuments = []; Changed(); }
    /// <summary>Resolves a supplied catalog hint through the original operation and adopts only its verified settings effect.</summary>
    public Task GoToDocumentAsync(int id, int? person = null, CatalogPath? sourceCatalogHint = null) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs) return;
        var preferred = person is { } value && prefs.Order.Contains('L') ? CatalogPath.Root.With(CatalogAxis.Person, value) : sourceCatalogHint ?? Path;
        var resolved = await browser.ResolveAsync(id, preferred, prefs, token);
        await ApplyResolvedDocumentAsync(id, resolved, prefs, token);
    });
    /// <summary>Original return/save navigation with an explicitly captured source context, never a guessed noncatalog prefix.</summary>
    public Task GoToOriginalDocumentAsync(int id, CatalogResolutionHint hint) => Submit(false, async token =>
    {
        if (Preferences is not { } prefs) return;
        var resolved = await browser.ResolveOriginalAsync(id, hint, prefs, token);
        await ApplyResolvedDocumentAsync(id, resolved, prefs, token);
    });
    /// <summary>Publishes only a current route/card, retaining a verified settings receipt even when late cancellation rejects navigation.</summary>
    private async Task ApplyResolvedDocumentAsync(int id, CatalogResolution resolved, CatalogPreferences prefs, CancellationToken token)
    {
        if (resolved.ReconciledSession is { } session) AdoptResolvedSession(session);
        token.ThrowIfCancellationRequested();
        prefs = Preferences ?? prefs;
        if (resolved.Path is null) { Status = resolved.Reason ?? "Контекст недоступен."; return; }
        if (resolved.Route is { } route && !await RestoreRouteAsync(route, prefs, token)) return;
        selectionTarget = resolved.Path; pinnedSelectionTarget = null; await LoadPathAsync(resolved.Path, 0, true, token);
        // The resolved row may lie beyond the first page. Read its authorized card independently of viewport membership.
        var details = await browser.DetailsAsync(id, Path, prefs, token); token.ThrowIfCancellationRequested(); Details = details;
    }
    /// <summary>Adopts an independently verified original server settings change before any path/card is published under it.</summary>
    private void AdoptResolvedSession(CatalogSession session)
    {
        if (session.EmployeeId != EmployeeId || session.Preferences is not { } preferences) throw new CatalogAccessException(Guid.NewGuid(), true);
        Preferences = preferences; organizationCaption = session.CurrentOrganizationCaption; back.Clear(); confirmation = null;
        Documents = []; Details = null; LinkedDocuments = []; Offset = 0; HasMore = false; nodeContext = null; ClearPinnedSelection();
        Path = selectionTarget = CatalogPath.Root; pinnedSelectionTarget = null;
        Roots = [new(new(CatalogPath.Root, RootCaption, CatalogNodeKind.Type, preferences.Order.Length > 0)) { IsSelected = true }];
        RequiresReconciliation = false;
    }
    /// <summary>Expands only route ancestors and seeks one bounded child page; missing nodes retain the nearest valid context.</summary>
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
    /// <summary>Loads one direct bases/results level; returning to an already visited document is explicit, not recursive.</summary>
    public Task LinksAsync(CatalogLinkDirection direction) => Submit(false, async token =>
    { if (Details is { } details) { var page = await browser.LinkedAsync(details.DocumentId, direction, new(), token); token.ThrowIfCancellationRequested(); LinkedDocuments = page.Items; Status = page.HasMore ? "Первые 100 связей; выберите документ для перехода." : "Связи документа загружены."; } });
    /// <summary>Explicit preferences initialization/update, with captured CAS and no writes after unresolved failures.</summary>
    public Task SavePreferencesAsync(CatalogPreferences value) => SavePreferencesAsync(value, Preferences);
    /// <summary>Uses the snapshot captured when a settings dialog opened, even if another read later changed local preferences.</summary>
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
    /// <summary>Captures a separate folder-grant confirmation; editing/context navigation invalidates it.</summary>
    public void RequestShare(int recipient)
        => RequestCapturedShare(new(Path, Preferences ?? new(null), recipient));
    /// <summary>Validates a serialized single-recipient choice in the portable ViewModel and preserves the captured folder/preferences.</summary>
    public int? RequestCapturedRecipient(CatalogPath path, CatalogPreferences preferences, string? selection)
    {
        if (!IdentityInput.TryParse(selection, 1, out var ids, out _)) return null;
        RequestCapturedShare(new(path, preferences, ids[0])); return CanConfirmShare ? ids[0] : null;
    }
    /// <summary>Rejects a detached recipient choice if the folder/preferences changed while the picker was open.</summary>
    public void RequestCapturedShare(CatalogShareRequest request)
    {
        confirmation = null;
        int recipient = request.RecipientId;
        if (IsBusy || RequiresReconciliation || nodeContext is not null || Preferences is not { } prefs || recipient <= 0 || Path.TypeId is null || Path.PersonId is null && prefs.CurrentOrganizationId is null) return;
        if (request.Path != Path || request.Preferences != prefs) { Status = "Папка или настройки изменились. Повторите выбор получателя."; Changed(); return; }
        confirmation = request; Status = $"Передать текущий состав папки {Path.Value} сотруднику {recipient}? Защищённые документы исключаются."; Changed();
    }
    /// <summary>Invalidates captured grants on recipient edits/cancel without executing a write.</summary>
    public void CancelShare() { confirmation = null; Changed(); }
    /// <summary>Executes only the exact separately confirmed request; server rechecks context and recipient.</summary>
    public Task ConfirmShareAsync()
    {
        if (!CanConfirmShare) return Task.CompletedTask; var request = confirmation!; confirmation = null;
        return Submit(true, async token => { RequiresReconciliation = true; var receipt = await browser.ShareAsync(request, token); RequiresReconciliation = false; Status = receipt.Outcome == CatalogWriteOutcome.Completed ? $"Права переданы: {receipt.ChangedCount}. Рабочие расположения не изменены." : Describe(receipt.Outcome); });
    }
    /// <summary>Cancels a current read/write without retry; uncertain mutation remains quarantined.</summary>
    public void Cancel() => current?.Cancel();
    private static string Describe(CatalogWriteOutcome outcome) => outcome switch
    { CatalogWriteOutcome.ContextChanged => "Настройки изменены другим сеансом. Обновите каталог и повторите подтверждение.", CatalogWriteOutcome.OrganizationDenied => "Организация недоступна текущему сотруднику.", CatalogWriteOutcome.RecipientMissing => "Получатель больше не доступен.", CatalogWriteOutcome.PathMissing => "Тип или лицо папки больше не существует.", _ => "Текущий сотрудник не определён." };
    private bool Contains(CatalogNavigationNode node) => Flatten(Roots).Any(x => ReferenceEquals(x, node));
    private static IEnumerable<CatalogNavigationNode> Flatten(IEnumerable<CatalogNavigationNode> nodes)
    { var pending = new Queue<CatalogNavigationNode>(nodes); var visited = new HashSet<CatalogNavigationNode>(); while (pending.TryDequeue(out var node)) if (!node.IsPlaceholder && visited.Add(node)) { yield return node; foreach (var child in node.Children) pending.Enqueue(child); } }
    /// <summary>Latest read replaces one pending read; writes retain exclusive ownership until observed completion.</summary>
    private Task Submit(bool write, Func<CancellationToken, Task> action)
    {
        if (closed || writing) return Task.CompletedTask;
        confirmation = null; current?.Cancel(); long version = ++revision;
        if (queue.Reader.TryRead(out var skipped)) skipped.Completion.TrySetResult();
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!queue.Writer.TryWrite(new(version, write, action, completion))) throw new InvalidOperationException("Catalog queue capacity invariant.");
        IsBusy = true; writing = write; consumer ??= ConsumeAsync(); Changed(); return completion.Task;
    }
    /// <summary>Single presentation-context consumer observes every cancellation/error and drains accepted Tasks on shutdown.</summary>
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
    /// <summary>Rejects new requests and observes the only consumer before releasing cancellation resources.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= CloseAsync());
    private async Task CloseAsync() { closed = true; revision++; lifetime.Cancel(); queue.Writer.TryComplete(); if (consumer is not null) await consumer; lifetime.Dispose(); }
}
