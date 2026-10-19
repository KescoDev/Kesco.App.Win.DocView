using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Состояние и контроллер MVVM немодального окна работы с документом; текущий выбор главного окна не перенаправляет его запись.</summary>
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
    /// <summary>Зафиксированный идентификатор рабочего сотрудника: собственного, общего или замещаемого; поставщики проверяют текущую учётную запись при каждом запросе.</summary>
    public int EmployeeId { get; } = employeeId;
    /// <summary>Разрешённый документ и текущие размещения либо null при загрузке или после ошибки.</summary>
    public DocumentWorkState? State { get; private set; }
    /// <summary>Управление папками остаётся правом владельца даже при разрешении работы через замещение.</summary>
    public bool CanManageFolders { get; private set; }
    /// <summary>Текущие разрешённые назначения с полными отображаемыми путями, включая явный корень.</summary>
    public IReadOnlyList<FolderDestination> Destinations { get; private set; } = [];
    /// <summary>Пути фактических размещений; параллельно удалённая папка обозначается без подбора другого назначения.</summary>
    public IReadOnlyList<string> Locations
    {
        get
        {
            if (State is null) return [];
            // Индексируем один раз на снимок; обход всех назначений для каждого размещения даёт квадратичный рост.
            var captions = Destinations.ToDictionary(x => x.Key, x => x.Caption);
            return State.Placements.Select(x => captions.TryGetValue(x.Folder, out string? caption) ? caption : $"Папка #{x.Folder.FolderId}").ToArray();
        }
    }
    /// <summary>Выполняется одна операция; интерфейс и повторные вызовы не запускают другую.</summary>
    public bool IsBusy { get; private set; }
    /// <summary>Наблюдаемый результат или ошибка в самом окне; не содержит исходного текста поставщика и содержимого документа.</summary>
    public string Status { get; private set; } = "Введите код документа.";
    /// <summary>Сохраняемое требование обновления владельца, включая возможную запись с потерянным ответом.</summary>
    public bool RequiresOwnerRefresh { get; private set; }
    /// <summary>Блокирует запись до явного успешного чтения для сверки неизвестного исхода.</summary>
    public bool RequiresRefresh { get; private set; }
    /// <summary>Собственный редактор создания папки; существующее представление имени MVVM использует его без выбора главного окна.</summary>
    public IFolderNameEditor? FolderEditor { get; private set; }
    /// <summary>Последнее подтверждение добавления, сохраняемое при ошибке последующего чтения или закрытия.</summary>
    public WorkPlacementReceipt? Receipt { get; private set; }
    /// <summary>Вызывается привязками состояния WPF; все изменения происходят в контексте представления владельца.</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Действие AddToWork исходной системы применяется только при отсутствии текущих рабочих размещений выбранного документа.</summary>
    public bool CanAddTo(WorkFolderKey destination) => !disposed && !IsBusy && FolderEditor is null && !RequiresRefresh &&
        State is { Placements.Count: 0 } && Destinations.Any(x => x.Key == destination);

    /// <summary>Читает положительный код без записи результатов поиска; недопустимый ввод очищает прежнее состояние доступных действий.</summary>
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

    /// <summary>Однократно фиксирует загруженный документ и назначение; повторные запросы разделяют активную задачу.</summary>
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

    /// <summary>Запускает существующее создание папки для зафиксированного собственного назначения; до SaveAsync записи нет.</summary>
    public IFolderNameEditor BeginCreateFolder(WorkFolderKey parent)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (!CanCreateFolderAt(parent)) throw new InvalidOperationException("Folder creation unavailable.");
        return FolderEditor = new FolderCreateViewModel(new(parent, "", [], true), creator);
    }
    /// <summary>Возможность создания папки только владельцем, общая для представления и фактического начала операции.</summary>
    public bool CanCreateFolderAt(WorkFolderKey? parent) => !disposed && parent is { } key && CanManageFolders && !IsBusy && FolderEditor is null && !RequiresRefresh && State is not null && Destinations.Any(x => x.Key == key);

    /// <summary>Наблюдает освобождение дочернего редактора и перечитывает назначения; создание и неизвестный исход также требуют обновления владельца.</summary>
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

    /// <summary>Строит пути из проверенной рабочей области без рекурсии WPF и отдельных вызовов поставщика для каждой папки.</summary>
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
    /// <summary>Наблюдает все асинхронные ошибки; неудачное добавление сохраняет требование сверки, установленное до записи.</summary>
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
    /// <summary>Отменяет собственные операции и дочерний редактор, ожидает их завершения перед освобождением состояния окном.</summary>
    public ValueTask DisposeAsync() => new(disposal ??= DisposeCoreAsync());
    private async Task DisposeCoreAsync()
    { disposed = true; lifetime.Cancel(); if (FolderEditor is { } editor) await editor.DisposeAsync(); await active; lifetime.Dispose(); }
}
