using System.ComponentModel;
using System.Runtime.CompilerServices;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>A work-folder tree item with a stable automation identity; no WPF types are required.</summary>
public sealed record FolderNode(WorkFolderKey Key, string Name, IReadOnlyList<FolderNode> Children)
{
    /// <summary>Stable selector for the scoped Windows UI test driver.</summary>
    public string AutomationId => $"Folder.{Key.EmployeeId}.{Key.FolderId ?? 0}";
    /// <summary>Only employee roots expand automatically; deep folder hierarchies remain lazy in WPF.</summary>
    public bool IsRoot => Key.FolderId is null;
}

/// <summary>Testable state for the archive tree, paged work list and metadata card.</summary>
/// <remarks>
/// The WPF window owns this model and calls/awaits its methods on the UI context. It owns two bounded
/// request slots; shutdown disposes both. Selection reads metadata only, without marking documents read.
/// Every load has visible busy/error/cancel state. Changing a folder clears old documents and the card immediately.
/// </remarks>
public sealed class ArchiveViewModel(ArchiveBrowser browser) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly LatestOperation navigation = new();
    private readonly LatestOperation selection = new();
    private IReadOnlyList<FolderNode> folders = [];
    private IReadOnlyList<WorkDocument> documents = [];
    private DocumentDetails? details;
    private FolderNode? selectedFolder;
    private WorkDocument? selectedDocument;
    private string status = "Загрузка архива…";
    private string error = "";
    private bool busy, cardBusy, hasMore;
    private int offset;

    /// <summary>Notifies the owning presentation context after a current request updates visible state.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Validated hierarchy for the current authenticated workspace.</summary>
    public IReadOnlyList<FolderNode> Folders { get => folders; private set => Set(ref folders, value); }
    /// <summary>Only the current bounded page; replaced atomically after a successful load.</summary>
    public IReadOnlyList<WorkDocument> Documents { get => documents; private set => Set(ref documents, value); }
    /// <summary>Current metadata card; cleared immediately on selection/context changes.</summary>
    public DocumentDetails? Details { get => details; private set => Set(ref details, value); }
    /// <summary>Folder whose list is being shown or loaded.</summary>
    public FolderNode? SelectedFolder { get => selectedFolder; private set => Set(ref selectedFolder, value); }
    /// <summary>Visible row requested by the user, independently of card loading completion.</summary>
    public WorkDocument? SelectedDocument { get => selectedDocument; private set => Set(ref selectedDocument, value); }
    /// <summary>User-visible loading, empty, cancellation or page-range information.</summary>
    public string Status { get => status; private set => Set(ref status, value); }
    /// <summary>Sanitized actionable failure text; contains no driver message or document content.</summary>
    public string Error { get => error; private set => Set(ref error, value); }
    /// <summary>A navigation/list request is still owned by the navigation slot.</summary>
    public bool IsBusy { get => busy; private set => Set(ref busy, value); }
    /// <summary>The metadata slot is loading the selected document.</summary>
    public bool IsCardBusy { get => cardBusy; private set => Set(ref cardBusy, value); }
    /// <summary>Enables forward paging only after a successful look-ahead result.</summary>
    public bool HasMore { get => hasMore; private set => Set(ref hasMore, value); }
    /// <summary>Start of the current page in server ordering.</summary>
    public int Offset { get => offset; private set => Set(ref offset, value); }

    /// <summary>Loads authorized navigation and the first root list. An unregistered login produces an explicit empty-workspace state.</summary>
    public async Task RefreshAsync()
    {
        selection.Cancel(); Details = null; SelectedDocument = null; Documents = []; Error = ""; HasMore = false;
        bool applied = false;
        var previous = SelectedFolder?.Key;
        await navigation.RunAsync(browser.LoadWorkspaceAsync, snapshot =>
        {
            Folders = BuildTree(snapshot);
            SelectedFolder = Flatten(Folders).FirstOrDefault(x => x.Key == previous) ?? Folders.FirstOrDefault();
            Status = Folders.Count == 0 ? "Для текущей учётной записи нет доступного рабочего архива." : "Выберите папку.";
            applied = true;
        }, ReportError, value => IsBusy = value);
        if (applied && SelectedFolder is { } folder) await SelectFolderAsync(folder);
    }

    /// <summary>Switches the visible folder and resets paging, invalidating the previous card before loading.</summary>
    public Task SelectFolderAsync(FolderNode folder)
    {
        if (!Flatten(Folders).Any(x => x.Key == folder.Key)) throw new ArgumentException("Folder is not in the visible workspace.");
        SelectedFolder = folder;
        return LoadPageAsync(0);
    }

    /// <summary>Changes one page while retaining server ordering; the UI enables these actions only for known boundaries.</summary>
    public Task ChangePageAsync(int direction) => direction switch
    {
        1 when HasMore => LoadPageAsync(Offset + 100),
        -1 when Offset >= 100 => LoadPageAsync(Offset - 100),
        _ => Task.CompletedTask
    };

    /// <summary>Loads only a currently visible row's metadata and rejects stale completions after a new selection.</summary>
    public Task SelectDocumentAsync(WorkDocument? document)
    {
        selection.Cancel(); Details = null; SelectedDocument = document; Error = "";
        if (document is null || SelectedFolder is null) return Task.CompletedTask;
        if (!Documents.Contains(document)) throw new ArgumentException("Document is not in the current page.");
        var folder = SelectedFolder.Key;
        return selection.RunAsync(token => browser.LoadDocumentAsync(folder, document.DocumentId, token), result =>
        {
            Details = result;
            if (result is null) Status = "Документ больше недоступен в этой папке. Обновите список.";
        }, ReportError, value => IsCardBusy = value);
    }

    /// <summary>Cancels outstanding reads; previously selected document contents stay cleared.</summary>
    public void Cancel() { navigation.Cancel(); selection.Cancel(); Status = "Загрузка отменена."; }

    /// <summary>Surfaces a logged presentation failure without exposing arbitrary exception messages.</summary>
    public void ShowInteractionFailure() { Error = "Не удалось выполнить действие. Подробности записаны в журнале."; }

    /// <summary>Cancels and observes both owned loaders when the archive window closes.</summary>
    public async ValueTask DisposeAsync() { await navigation.DisposeAsync(); await selection.DisposeAsync(); }

    private Task LoadPageAsync(int newOffset)
    {
        if (SelectedFolder is null) return Task.CompletedTask;
        selection.Cancel(); Details = null; SelectedDocument = null; Documents = []; HasMore = false; Error = "";
        Offset = newOffset; Status = "Загрузка документов…";
        var key = SelectedFolder.Key;
        return navigation.RunAsync(token => browser.LoadDocumentsAsync(key, new PageRequest(newOffset), token), page =>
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

    /// <summary>Builds the already validated ownership hierarchy in L order, with a root for each authorized employee.</summary>
    private static IReadOnlyList<FolderNode> BuildTree(ArchiveWorkspace snapshot)
    {
        var children = snapshot.Folders.OrderBy(x => x.SortOrder).ToLookup(x => (x.Key.EmployeeId, x.ParentId));
        var built = new Dictionary<WorkFolderKey, FolderNode>();
        var pending = new Stack<(WorkFolderKey Key, string Name, bool Visited)>();
        foreach (var employee in snapshot.Employees) pending.Push((new(employee.Id), $"В работе ({employee.Name})", false));
        while (pending.TryPop(out var entry))
        {
            var descendants = children[(entry.Key.EmployeeId, entry.Key.FolderId)];
            if (entry.Visited) built[entry.Key] = new(entry.Key, entry.Name, descendants.Select(x => built[x.Key]).ToArray());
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
