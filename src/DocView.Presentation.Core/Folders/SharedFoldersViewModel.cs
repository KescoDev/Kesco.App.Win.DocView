using System.Collections.ObjectModel;
using System.ComponentModel;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Portable shared-root/folder visual state, distinct from substituted Work FolderNode identities.</summary>
public sealed class SharedFolderNode : INotifyPropertyChanged
{
    private bool expanded, selected;
    internal SharedFolderNode(SharedFolder? folder = null, bool placeholder = false) { Folder = folder; IsPlaceholder = placeholder; }
    /// <summary>Expansion hint only; never an executable folder/root.</summary>
    public bool IsPlaceholder { get; }
    /// <summary>Null denotes the presentation-only common root; it can never be a membership destination.</summary>
    public SharedFolder? Folder { get; }
    /// <summary>Recognizable source name with effective rights and actual owner, without inventing a foreign employee root.</summary>
    public string Caption => IsPlaceholder ? "Раскрыть ветку…" : Folder is { } f ? $"{f.Name} — {f.OwnerName} ({(f.Access == SharedFolderAccess.FullAccess ? "полный доступ" : "чтение")})" : "Общие папки";
    /// <summary>Lazy WPF hierarchy; nodes are framework neutral, no document pages are preloaded.</summary>
    public ObservableCollection<SharedFolderNode> Children { get; } = [];
    /// <summary>Shared documents are not treated as unread messages for a foreign owner.</summary>
    public bool HasUnread => false;
    /// <summary>Stable identity distinguishes the same physical folder in Work and Shared navigation.</summary>
    public string AutomationId => IsPlaceholder ? "SharedFolder.Placeholder" : Folder is { } f ? $"SharedFolder.{f.Key.OwnerId}.{f.Key.FolderId}" : "SharedFolder.Root";
    /// <summary>Two-way tree expansion; first root expansion requests metadata only.</summary>
    public bool IsExpanded { get => expanded; set { expanded = value; Changed(); } }
    /// <summary>Controller-restored selected tree state.</summary>
    public bool IsSelected { get => selected; internal set { selected = value; Changed(); } }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
}

/// <summary>Shared navigation and paged reads for the common workspace; no normal Work mutation capability is granted.</summary>
/// <remarks>Presentation calls/awaits methods on its context. One replaceable navigation slot and one metadata slot
/// cancel stale requests; generation checks prevent late cards. Each slot is bounded to one owned operation.
/// Close cancels/drains both before providers are released. No timers, automatic read marks or writes.</remarks>
public sealed class SharedFoldersViewModel(SharedFolderService service) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation navigation = new(), card = new();
    private bool closed, selectionActive; private long revision;
    /// <summary>Presentation-only root exists without eagerly reading the shared tree.</summary>
    public SharedFolderNode Root { get; } = CreateRoot();
    private static SharedFolderNode CreateRoot() { var root = new SharedFolderNode(); root.Children.Add(new(placeholder: true)); return root; }
    private IReadOnlyList<SharedFolderNode>? roots;
    /// <summary>Root collection shared with Main's existing TreeView.</summary>
    public IReadOnlyList<SharedFolderNode> Roots => roots ??= [Root];
    /// <summary>Currently selected actual shared folder, or null at the common root/after revocation.</summary>
    public SharedFolder? Selected { get; private set; }
    /// <summary>Confirmed metadata from independently authorized current membership.</summary>
    public DocumentDetails? Details { get; private set; }
    /// <summary>Bounded current page; no owner-root rows are fabricated.</summary>
    public IReadOnlyList<WorkDocument> Documents { get; private set; } = [];
    /// <summary>Source-specific viewer context, independently guarded by every adapter.</summary>
    public SharedDocumentContext? ReadContext => Selected is { } folder ? new(folder.Key) : null;
    /// <summary>Current tree/list read owns its request slot.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Current single-card read owns its request slot.</summary>
    public bool IsCardBusy { get; private set; }
    /// <summary>Safe empty/loading/access status.</summary>
    public string Status { get; private set; } = "Раскройте общие папки.";
    /// <summary>Dependency failures never expose SQL or personal captions.</summary>
    public string Error { get; private set; } = "";
    /// <summary>Current page offset.</summary>
    public int Offset { get; private set; }
    /// <summary>Provider look-ahead, not a guessed total.</summary>
    public bool HasMore { get; private set; }
    /// <summary>Server ordering for this source's display profile.</summary>
    public DocumentSort Sort { get; private set; } = DocumentSort.Default;
    /// <summary>Whether root metadata has been read successfully.</summary>
    public bool Loaded { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Reads shared names only on first explicit root expansion; refresh remains authoritative.</summary>
    public Task ExpandAsync() => Loaded || closed ? Task.CompletedTask : RefreshAsync();
    /// <summary>Installs the owning workspace's style ordering before selection without persisting anything here.</summary>
    public void ConfigureSort(DocumentSort sort) => Sort = sort;
    /// <summary>Chooses a current tree node and starts only its first page, clearing the previous card immediately.</summary>
    public Task SelectAsync(SharedFolderNode node)
    {
        if (closed || node.IsPlaceholder || !Flatten().Contains(node)) return Task.CompletedTask;
        selectionActive = true;
        foreach (var item in Flatten()) item.IsSelected = ReferenceEquals(item, node);
        Selected = node.Folder; Offset = 0; ClearCard(); Documents = []; HasMore = false; Error = ""; revision++;
        if (node.Folder is null) { Changed(); return ExpandAsync(); }
        return LoadPageAsync(0);
    }
    /// <summary>Rechecks navigation and selected folder; a revoked grant clears stale rows instead of showing old content.</summary>
    public Task RefreshAsync(CancellationToken token = default)
    {
        if (closed) return Task.CompletedTask; var key = Selected?.Key; long current = ++revision; ClearCard(); Documents = []; HasMore = false; Error = "";
        return navigation.RunAsync(async ct =>
        {
            var rows = await service.ReadFoldersAsync(ct); var selected = rows.SingleOrDefault(x => x.Key == key);
            var page = selected is null ? null : await service.ReadDocumentsAsync(selected.Key, new(Offset, sort: Sort), ct);
            return (rows, selected, page);
        }, result =>
        {
            if (current != revision) return; BuildTree(result.rows); Loaded = true; Selected = result.page is null ? null : result.selected;
            if (key is not null && Selected is null) { Documents = []; Offset = 0; Status = "Общая папка больше недоступна."; }
            else ApplyPage(result.page); Changed();
        }, Failure, value => { IsBusy = value; Changed(); }, token);
    }
    /// <summary>Changes full-list ordering and restarts page zero, without sorting only visible rows.</summary>
    public Task SetSortAsync(DocumentSort sort) { Sort = sort; return LoadPageAsync(0); }
    /// <summary>Changes one bounded page; previous media/card is immediately invalidated.</summary>
    public Task PageAsync(int direction) => direction == 1 && HasMore ? LoadPageAsync(Offset + 100) : direction == -1 && Offset > 0 ? LoadPageAsync(Math.Max(0, Offset - 100)) : Task.CompletedTask;
    /// <summary>Appends one authorized page and keeps an existing selected card on ordinary read failures.</summary>
    public Task LoadMoreAsync()
    {
        if (closed || IsBusy || !HasMore || Selected is not { } folder) return Task.CompletedTask;
        int next = checked(Offset + 100); var request = new PageRequest(next, sort: Sort);
        return navigation.RunAsync(ct => service.ReadDocumentsAsync(folder.Key, request, ct), page =>
        {
            if (page is null) { Selected = null; ClearCard(); ApplyPage(null); return; }
            Documents = Documents.Concat(page.Items).DistinctBy(row => row.WorkItemId).ToArray();
            Offset = next; HasMore = page.HasMore; Error = ""; Status = $"Документы: {Documents.Count}."; Changed();
        }, _ => { Error = "Не удалось дочитать общую папку. Повторите загрузку."; Changed(); }, value => { IsBusy = value; Changed(); });
    }
    private Task LoadPageAsync(int offset)
    {
        if (closed || Selected is not { } folder) return Task.CompletedTask; Offset = offset; long current = ++revision; ClearCard(); Documents = []; HasMore = false; Error = ""; Status = "Загрузка общей папки…";
        return navigation.RunAsync(ct => service.ReadDocumentsAsync(folder.Key, new(offset, sort: Sort), ct), page => { if (current != revision) return; if (page is null) Selected = null; ApplyPage(page); }, Failure, value => { IsBusy = value; Changed(); });
    }
    /// <summary>Reads one visible row only; late selection completions cannot publish into a different source.</summary>
    public Task SelectDocumentAsync(int id)
    {
        if (closed || Selected is not { } folder || Documents.All(x => x.DocumentId != id)) return Task.CompletedTask; long current = ++revision; ClearCard();
        return card.RunAsync(ct => service.ReadDocumentAsync(folder.Key, id, ct), value => { if (current != revision) return; Details = value; if (value is null) Error = "Документ больше недоступен."; Changed(); }, Failure, value => { IsCardBusy = value; Changed(); });
    }
    /// <summary>Clears media prerequisites when multiple rows/source changes invalidate single-card selection.</summary>
    public void ClearDocumentSelection() { revision++; ClearCard(); Changed(); }
    /// <summary>Invalidates old reads when switching to Work/Catalog/Search.</summary>
    public void Cancel()
    {
        revision++; navigation.Cancel(); selectionActive = false;
        foreach (var node in Flatten()) node.IsSelected = false;
        ClearCard(); Changed();
    }
    private void ClearCard() { card.Cancel(); Details = null; }
    private void ApplyPage(DocumentPage? page) { Documents = page?.Items ?? []; HasMore = page?.HasMore ?? false; Status = page is null ? "Выберите общую папку." : Documents.Count == 0 ? "В папке нет доступных документов." : $"Документы {Offset + 1}–{Offset + Documents.Count}"; Changed(); }
    private void Failure(Exception error) { Documents = []; Details = null; HasMore = false; Error = "Не удалось загрузить общий доступ. Обновите данные."; Changed(); }
    private void BuildTree(IReadOnlyList<SharedFolder> rows)
    {
        var previous = Flatten().ToDictionary(x => x.AutomationId, x => x.IsExpanded); var nodes = rows.ToDictionary(x => x.Key, x => new SharedFolderNode(x)); Root.Children.Clear();
        foreach (var row in rows.OrderBy(x => x.Key.OwnerId).ThenBy(x => x.SortOrder))
        {
            var node = nodes[row.Key]; if (previous.TryGetValue(node.AutomationId, out var expanded)) node.IsExpanded = expanded;
            node.IsSelected = selectionActive && row.Key == Selected?.Key; if (row.ParentId is { } parent) nodes[new(row.Key.OwnerId, parent)].Children.Add(node); else Root.Children.Add(node);
        }
    }
    private IEnumerable<SharedFolderNode> Flatten() { var pending = new Stack<SharedFolderNode>(); pending.Push(Root); while (pending.TryPop(out var node)) { yield return node; foreach (var child in node.Children.Reverse()) pending.Push(child); } }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels/drains owned reads; it does not own shared providers or Main's media controllers.</summary>
    public async ValueTask DisposeAsync() { if (closed) return; closed = true; revision++; await navigation.DisposeAsync(); await card.DisposeAsync(); }
}
