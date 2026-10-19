using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>MVVM state/controller for one modeless document-work window; current main-window selection cannot redirect its write.</summary>
/// <remarks>
/// Owns one read/write task and optional folder-name editor on the presentation context. Caller awaits every action.
/// Close cancels and drains both. A successful write or uncertain response requires owner-list refresh on close.
/// Reading a new code clears old state first; errors never leave an old document actionable. No automatic write retries.
/// </remarks>
public sealed class DocumentWorkViewModel(int employeeId, DocumentWorkService service, ArchiveBrowser browser, FolderCreator creator, WorkHistoryViewModel? history = null) : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly CancellationTokenSource lifetime = new();
    private Task active = Task.CompletedTask;
    private Task? disposal;
    private bool disposed;
    /// <summary>Captured work employee identity (own/common/substitution); providers verify the current login on every request.</summary>
    public int EmployeeId { get; } = employeeId;
    /// <summary>Authorized document and its current placements, or null while loading/after failure.</summary>
    public DocumentWorkState? State { get; private set; }
    /// <summary>Folder administration remains own-only even when work is authorized by substitution.</summary>
    public bool CanManageFolders { get; private set; }
    /// <summary>Current authorized destinations with full display paths, including the explicit root.</summary>
    public IReadOnlyList<FolderDestination> Destinations { get; private set; } = [];
    /// <summary>Display paths of actual placements; a concurrently removed folder is identified without guessing another destination.</summary>
    public IReadOnlyList<string> Locations
    {
        get
        {
            if (State is null) return [];
            // Index once per snapshot; scanning every destination for every placement grows quadratically.
            var captions = Destinations.ToDictionary(x => x.Key, x => x.Caption);
            return State.Placements.Select(x => captions.TryGetValue(x.Folder, out string? caption) ? caption : $"Папка #{x.Folder.FolderId}").ToArray();
        }
    }
    /// <summary>One operation is active; UI and duplicate calls cannot start another.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Observed inline outcome/error; contains no raw provider text or document contents.</summary>
    public string Status { get; private set; } = "Введите код документа.";
    /// <summary>Sticky owner-refresh requirement, including possibly committed writes whose response was lost.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Disables writes until an explicit successful read reconciles an uncertain outcome.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Owned create-folder editor; existing MVVM name view can use it without routing through main-window selection.</summary>
    public IFolderNameEditor? FolderEditor { get; private set; }
    /// <summary>Last confirmed add receipt, retained if subsequent reading or closing fails.</summary>
    public WorkPlacementReceipt? Receipt { get; private set; }
    /// <summary>Called by WPF state bindings; all changes occur on the owning presentation context.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Legacy AddToWork applies only when the selected document has no current work memberships.</summary>
    public bool CanAddTo(WorkFolderKey destination) => !disposed && !IsBusy && FolderEditor is null && !RequiresRefresh &&
        State is { Placements.Count: 0 } && Destinations.Any(x => x.Key == destination);

    /// <summary>Reads a positive code without search-result writes; invalid input clears previous actionable state.</summary>
    public Task LoadAsync(string input)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (FolderEditor is not null) return Task.CompletedTask;
        State = null; Receipt = null; Destinations = []; CanManageFolders = false;
        if (!int.TryParse(input.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
        { Status = "Введите положительный код документа."; Changed(); return Task.CompletedTask; }
        return StartAsync(async () =>
        {
            await LoadDestinationsAsync();
            State = await service.ReadAsync(id, EmployeeId, lifetime.Token);
            RequiresRefresh = false;
            Status = State is null ? "Документ не найден или недоступен." : State.Placements.Count == 0 ? "Документ ещё не находится в работе." : "Документ уже находится в работе.";
        });
    }

    /// <summary>Captures the loaded document/destination once; duplicate requests share the active task.</summary>
    public Task AddAsync(WorkFolderKey destination)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (IsBusy) return active;
        if (!CanAddTo(destination)) return Task.CompletedTask;
        int id = State!.DocumentId;
        return StartAsync(async () =>
        {
            RequiresOwnerRefresh = true; RequiresRefresh = true;
            Receipt = await service.AddAsync(id, destination, lifetime.Token);
            if (Receipt is null) { Status = "Документ или папка больше недоступны. Обновите данные."; return; }
            history?.RecordAdded(Receipt);
            State = await service.ReadAsync(id, EmployeeId, lifetime.Token);
            RequiresRefresh = false;
            Status = State is null ? "Запись подтверждена, но документ больше недоступен." : Receipt.Created ? "Документ добавлен в работу." : "Документ уже находится в выбранной папке.";
        });
    }

    /// <summary>Starts the existing folder-create workflow against a captured own destination; no write occurs until SaveAsync.</summary>
    public IFolderNameEditor BeginCreateFolder(WorkFolderKey parent)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!CanCreateFolderAt(parent)) throw new InvalidOperationException("Folder creation unavailable.");
        return FolderEditor = new FolderCreateViewModel(new(parent, "", [], true), creator);
    }
    /// <summary>Owner-only folder creation capability reused by the View and actual begin operation.</summary>
    public bool CanCreateFolderAt(WorkFolderKey? parent) => !disposed && parent is { } key && CanManageFolders && !IsBusy && FolderEditor is null && !RequiresRefresh && State is not null && Destinations.Any(x => x.Key == key);

    /// <summary>Observes child editor disposal and rereads destinations; creation or uncertainty requires owner refresh too.</summary>
    public async Task CompleteCreateFolderAsync(IFolderNameEditor editor)
    {
        if (!ReferenceEquals(editor, FolderEditor)) return;
        try { await editor.DisposeAsync(); }
        finally
        {
            if (ReferenceEquals(editor, FolderEditor)) FolderEditor = null;
            RequiresOwnerRefresh |= editor.SavedFolder is not null || editor.RequiresRefresh;
            RequiresRefresh |= editor.RequiresRefresh;
        }
        if (!disposed) await StartAsync(LoadDestinationsAsync);
    }

    /// <summary>Builds display paths from a validated workspace without WPF recursion or provider calls per folder.</summary>
    private async Task LoadDestinationsAsync()
    {
        var workspace = await browser.LoadWorkspaceAsync(lifetime.Token);
        var owner = workspace.Employees.SingleOrDefault(x => x.Id == EmployeeId);
        CanManageFolders = owner?.CanManageFolders == true;
        if (owner is null) { Destinations = []; return; }
        var children = workspace.Folders.Where(x => x.Key.EmployeeId == EmployeeId).OrderBy(x => x.SortOrder).ToLookup(x => x.ParentId);
        var list = new List<FolderDestination>(); var pending = new Stack<FolderDestination>();
        pending.Push(new(new(EmployeeId), $"В работе ({owner.Name})"));
        while (pending.TryPop(out var item))
        { list.Add(item); foreach (var child in children[item.Key.FolderId].Reverse()) pending.Push(new(child.Key, item.Caption + " / " + child.Name)); }
        Destinations = list.AsReadOnly();
    }

    private Task StartAsync(Func<Task> action) { IsBusy = true; active = RunAsync(action); Changed(); return active; }
    /// <summary>Observes all asynchronous errors; a failed add keeps the reconciliation requirement set before the write.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { Status = "Операция отменена. Обновите данные для проверки результата."; }
        catch (DocumentWorkException error) { Status = $"{error.Message} Код: {error.DiagnosticReference}"; }
        catch (TimeoutException) { Status = "Время ожидания истекло. Обновите данные."; }
        catch (Exception) { Status = "Не удалось получить результат. Обновите данные."; }
        finally { IsBusy = false; Changed(); }
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <summary>Cancels and drains owned operations and child editor before the window releases its state.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); if (FolderEditor is { } editor) await editor.DisposeAsync(); await active; lifetime.Dispose(); }
}
