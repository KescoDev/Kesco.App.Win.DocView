using System.ComponentModel;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Доступные адаптеры, зафиксированные при сборке зависимостей; наличие возможности не заменяет разрешение поставщика.</summary>
public sealed record ArchiveShellCapabilities(bool Search, bool DocumentWork, bool WorkBatch, bool Mailing,
    bool Send, bool FolderRules, bool SharedFolders, bool DocumentProperties = false,
    bool NativeImageDelete = false, bool NativeArchiveMutation = false, bool NativeCopy = false,
    bool ElectronicFormPrint = false, bool NativeRecovery = false);

/// <summary>Фактическое состояние собственного окна от адаптера интерфейса; не содержит Window и объектов среды.</summary>
public sealed record ArchiveShellViewState(bool Closing = false, bool WorkDialogOpen = false,
    bool CatalogDialogOpen = false, bool SearchActionBusy = false, bool Initializing = false,
    bool NativeOperationOpen = false, bool NativeCopyReady = false);

/// <summary>Оболочка MVVM общего архива: доступность команд, наблюдаемые действия и привязанная ошибка взаимодействия.</summary>
/// <remarks>WPF/Avalonia composition supplies window-opening adapters as actions. Existing observable
/// controllers are child ViewModels; policy depends only on their state. The owner calls UpdateViewState
/// after physical dialog transitions and disposes this shell before shared model dependencies.
/// Model events invalidate commands on the same presentation context; no CommandManager or timers.</remarks>
public sealed class ArchiveShellViewModel : INotifyPropertyChanged, IAsyncDisposable
{
    private readonly ArchiveViewModel archive;
    private readonly FolderViewModel folders;
    private readonly WorkHistoryViewModel? history;
    private readonly ArchiveShellCapabilities capabilities;
    private readonly ILogger logger;
    private readonly Dictionary<string, AsyncUiCommand> commands = new(StringComparer.Ordinal);
    private readonly List<INotifyPropertyChanged> observed = [];
    private ArchiveShellViewState view = new();
    /// <summary>Общее наблюдаемое состояние списка, дерева и карточки для любой из двух интерфейсных сред.</summary>
    public ArchiveWorkspaceViewModel Workspace { get; }
    /// <summary>Фиксирует только независимые от среды зависимости и начинает наблюдение состояния; не запускает работу с базой данных.</summary>
    public ArchiveShellViewModel(ArchiveWorkspaceViewModel workspace, ArchiveViewModel archive,
        FolderViewModel folders, WorkHistoryViewModel? history, ArchiveShellCapabilities capabilities, ILogger logger)
    {
        Workspace = workspace; this.archive = archive; this.folders = folders; this.history = history;
        this.capabilities = capabilities; this.logger = logger;
        Observe(workspace); Observe(archive); Observe(folders); if (history is not null) Observe(history);
        if (archive.ReadMarks is not null) Observe(archive.ReadMarks);
        if (archive.Preview is not null) Observe(archive.Preview);
        if (archive.Messages is not null) Observe(archive.Messages);
    }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    /// <summary>Зарегистрированные команды из конечного каталога команд оболочки.</summary>
    public IReadOnlyDictionary<string, AsyncUiCommand> Commands => commands;
    /// <summary>Текущий оператор из уже разрешённого собственного корня, а не из выбора интерфейса.</summary>
    public int? OwnEmployeeId => archive.Folders.FirstOrDefault(x => x.CanCreate && x.IsRoot)?.Key.EmployeeId;
    private bool WorkIdle => !view.Closing && !view.Initializing && !view.SearchActionBusy && !archive.IsBusy && !view.WorkDialogOpen &&
        history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.ActiveEditor is null;
    private bool FolderIdle => !view.Closing && !view.Initializing && Workspace.IsWork && !view.CatalogDialogOpen && !view.WorkDialogOpen &&
        history?.IsBusy != true && archive.ReadMarks?.IsBusy != true;
    private bool SharedIdle => !view.Closing && !view.Initializing && capabilities.SharedFolders && !view.WorkDialogOpen &&
        !view.CatalogDialogOpen && folders.ActiveEditor is null && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && !Workspace.IsBusy;
    /// <summary>Сверка общего корня доступна вне конфликтующих собственных процессов.</summary>
    public bool CanUseSharedCommands => SharedIdle;
    /// <summary>Зафиксированный рабочий сотрудник для навигации по размещению; выбор строки каталога или общего доступа не означает делегирования.</summary>
    public int? WorkEmployeeId => Workspace.IsWork && archive.SelectedFolder?.CanManageWork == true ? archive.SelectedFolder.Key.EmployeeId : OwnEmployeeId;
    /// <summary>Пакетная возможность по текущему разрешённому рабочему выбору и настроенному адаптеру записи.</summary>
    public bool CanEditWork => CanOpenDocumentWork && capabilities.WorkBatch && archive.SelectedFolder?.CanManageWork == true && Workspace.CaptureWorkSelection().Length > 0;
    /// <summary>Текущая подпись переключения прочтения; единое правило применяется меню и панелью инструментов.</summary>
    public string ReadToggleCaption => Workspace.CaptureWorkSelection().Any(x => !x.IsRead) ? "Отметить прочитанным" : "Отметить непрочитанным";
    /// <summary>Создание в собственном корне исключено в подставленном и общем контекстах.</summary>
    public bool CanCreateFolder => FolderIdle && folders.CanCreate;
    /// <summary>Переименование собственной некорневой папки; активные диалоги и история предотвращают гонку изменений.</summary>
    public bool CanRenameFolder => FolderIdle && folders.CanRename;
    /// <summary>Зафиксированная возможность удаления собственной папки; сервер повторно проверяет текущие права.</summary>
    public bool CanDeleteFolder => !view.Closing && !view.Initializing && Workspace.IsWork && !view.WorkDialogOpen && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.CanDelete;
    /// <summary>Зафиксированная возможность перемещения собственной папки.</summary>
    public bool CanMoveFolder => !view.Closing && !view.Initializing && Workspace.IsWork && !view.WorkDialogOpen && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.CanMove;
    /// <summary>Поиск доступен только для прошедшего проверку собственного оператора и настроенного адаптера поиска.</summary>
    public bool CanOpenSearch => WorkIdle && !view.CatalogDialogOpen && capabilities.Search && OwnEmployeeId.HasValue;
    /// <summary>Управление списками рассылки требует адаптера, но не выбранной рабочей строки.</summary>
    public bool CanOpenMailingLists => WorkIdle && capabilities.Mailing;
    /// <summary>Штатная отправка из контекста базы использует зафиксированные архивные идентификаторы независимо от принадлежности к Work.</summary>
    public bool CanOpenSend => CanOpenMailingLists && capabilities.Send && !Workspace.IsBusy && OwnEmployeeId.HasValue &&
        Workspace.CaptureMessageSelection().Length is > 0 and <= 100;
    /// <summary>Редактор работы ограничен фактическим оператором и настроенным адаптером записи.</summary>
    public bool CanOpenDocumentWork => WorkIdle && capabilities.DocumentWork && OwnEmployeeId.HasValue;
    /// <summary>Одна зафиксированная карточка документа с настроенным адаптером свойств; поставщик определяет права просмотра и правки.</summary>
    public bool CanOpenDocumentProperties => WorkIdle && !view.CatalogDialogOpen && !Workspace.IsBusy && capabilities.DocumentProperties &&
        Workspace.SelectedCount == 1 && Workspace.Details is not null && Workspace.ReadContext is not null;
    /// <summary>Отметка прочтения недоступна после записи с неизвестным исходом до достоверной сверки.</summary>
    public bool CanMarkMessages => !view.Closing && !view.Initializing && !archive.IsBusy && archive.ReadMarks is { IsBusy: false, RequiresRefresh: false } &&
        !view.WorkDialogOpen && folders.ActiveEditor is null && history?.IsBusy != true && Workspace.CaptureWorkSelection().Length > 0;
    /// <summary>История выполняется последовательно с рабочими операциями, прочтением и папками независимо от контекста навигации.</summary>
    public bool CanUseHistory => !view.Closing && !view.Initializing && !archive.IsBusy && !view.WorkDialogOpen && history?.IsBusy != true &&
        archive.ReadMarks?.IsBusy != true && folders.ActiveEditor is null;
    /// <summary>Правила доступны для делегированных рабочих папок, а создание папок остаётся правом владельца.</summary>
    public bool CanOpenFolderRules => FolderIdle && folders.ActiveEditor is null && capabilities.FolderRules &&
        archive.SelectedFolder is { CanManageWork: true, Key.FolderId: not null };
    /// <summary>Только фактический владелец редактирует разрешения общей папки.</summary>
    public bool CanOpenOwnerSharedAccess => SharedIdle && Workspace.IsWork && archive.SelectedFolder is { CanCreate: true, Key.FolderId: not null };
    /// <summary>Любой допущенный к общей папке пользователь может просматривать свойства включения документов.</summary>
    public bool CanOpenSharedProperties => SharedIdle && Workspace.IsShared && Workspace.Shared?.Selected is not null;
    /// <summary>Изменение включения документов требует действующего разрешения FullAccess.</summary>
    public bool CanChangeSharedMembership => CanOpenSharedProperties && Workspace.Shared?.Selected?.Access == SharedFolderAccess.FullAccess;
    /// <summary>Фиксирует рабочие строки в Core перед передачей логики прочтения существующей дочерней модели представления с очередью.</summary>
    public Task MarkSelectedAsync(bool readOnly) => CanMarkMessages ? archive.ReadMarks!.MarkAsync(Workspace.CaptureWorkSelection(), readOnly) : Task.CompletedTask;
    /// <summary>Повторяет одно действие пользователя и согласует навигацию владельца; общая история не вызывает рабочие чтения владельца.</summary>
    public async Task ReplayHistoryAsync(bool forward, int count = 1)
    {
        if (!CanUseHistory || history is null || !(forward ? history.CanRedo : history.CanUndo)) return;
        if (!await Workspace.PrepareNavigationAsync()) return;
        if (Workspace.IsShared) { await history.ReplayAsync(forward, count); if (!view.Closing) await Workspace.RefreshAsync(); }
        else await new ArchiveInteractionService(archive).ReplayHistoryAsync(history, forward, count, () => !view.Closing);
        Workspace.ReconcileSelection();
    }
    /// <summary>Применяет фактические сведения о времени жизни и сбрасывает производные правила команд; ссылок на окна не хранит.</summary>
    public void UpdateViewState(ArchiveShellViewState value) { view = value; Changed(); }
    /// <summary>Регистрирует одну команду конечного набора и её адаптер интерфейса и навигации; повторная регистрация отклоняется.</summary>
    public AsyncUiCommand Register(string key, Func<Task> action)
    {
        if (commands.Count >= 128) throw new InvalidOperationException("Shell command capacity exceeded.");
        var command = new AsyncUiCommand((_, _) => action(), logger, _ => CanExecute(key), archive.ShowInteractionFailure);
        commands.Add(key, command); return command;
    }
    /// <summary>Общее правило панели, меню и клавишных адаптеров; неизвестные действия только представления доступны до закрытия.</summary>
    public bool CanExecute(string key) => !view.Closing && (!view.Initializing || key == "Archive.Cancel") && !Workspace.IsPreparingNavigation && (key switch
    {
        "Archive.Refresh" => !Workspace.IsBusy && folders.ActiveEditor is null && !view.WorkDialogOpen && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true,
        "Archive.Cancel" => Workspace.IsBusy || Workspace.IsCardBusy || archive.Preview?.IsBusy == true || archive.Messages?.IsBusy == true || archive.ReadMarks?.IsBusy == true,
        "Archive.CreateFolder" => CanCreateFolder,
        "Archive.RenameFolder" => CanRenameFolder,
        "Archive.DeleteFolder" => CanDeleteFolder,
        "Archive.MoveFolder" => CanMoveFolder,
        "Archive.FolderRules" => CanOpenFolderRules,
        "Folder.Share" => CanOpenOwnerSharedAccess,
        "SharedFolder.Properties" => CanOpenSharedProperties,
        "SharedFolder.Add" => CanChangeSharedMembership,
        "SharedFolder.Remove" => CanChangeSharedMembership && Workspace.CaptureSharedSelection().Length is > 0 and <= 100,
        "Archive.MailingLists" => CanOpenMailingLists,
        "Archive.SendMessage" => CanOpenSend,
        "Archive.MarkRead" => CanMarkMessages,
        "Archive.FindDocument" or "Archive.SearchFound" => CanOpenSearch,
        "Archive.WorkPlaces" => CanOpenDocumentWork && Workspace.Details is not null,
        "Menu.Properties" or "Menu.LinkDocument" or "Menu.AddForm" or "Menu.ChildForm" => CanOpenDocumentProperties,
        "Menu.NewWindow" => !Workspace.IsBusy && !Workspace.IsCardBusy && !view.WorkDialogOpen && !view.CatalogDialogOpen &&
            Workspace.ReadContext is not null && Workspace.Details is not null,
        "Menu.ArchiveImageOutput" => NativeSelectionIdle && Workspace.SelectedCount is > 0 and <= 16,
        "Menu.Print" => NativeSelectionIdle && (archive.Preview?.SelectedImage is not null ||
            capabilities.ElectronicFormPrint && archive.Preview?.SelectedVariant?.Kind == ContentVariantKind.ElectronicData),
        "Menu.NativeImageDelete" => NativeSelectionIdle && capabilities.NativeImageDelete && archive.Preview?.SelectedImage is not null,
        "Menu.NativeDocumentDelete" => NativeSelectionIdle && capabilities.NativeArchiveMutation && Workspace.SelectedCount == 1 && Workspace.Details is not null,
        "Menu.NativeElectronicDelete" => NativeSelectionIdle && capabilities.NativeArchiveMutation && Workspace.SelectedCount == 1 &&
            Workspace.Details is not null && archive.Preview?.SelectedVariant?.Kind == ContentVariantKind.ElectronicData,
        "Menu.NativeMerge" => NativeSelectionIdle && capabilities.NativeArchiveMutation && Workspace.SelectedCount == 2,
        "Menu.NativeCopy" => NativeSelectionIdle && capabilities.NativeCopy && view.NativeCopyReady && Workspace.SelectedCount == 1 && Workspace.Details is not null,
        "Menu.NativeExactRecovery" => WorkIdle && !view.CatalogDialogOpen && !view.NativeOperationOpen && capabilities.NativeRecovery && OwnEmployeeId is > 0,
        "Menu.Save" or "Menu.NativeRecovery" => WorkIdle && !view.CatalogDialogOpen && !view.NativeOperationOpen,
        "Menu.NativeRendition" => NativeSelectionIdle && Workspace.SelectedCount == 1 && Workspace.Details is not null,
        "Menu.ScannerAdd" => NativeSelectionIdle && Workspace.SelectedCount == 1 && Workspace.Details is not null,
        "Menu.ResetColumns" => WorkIdle && !Workspace.IsBusy && !Workspace.IsCardBusy && !view.CatalogDialogOpen,
        "Menu.Email" => NativeSelectionIdle && Workspace.SelectedCount > 0,
        "Menu.MailHistory" => NativeSelectionIdle && archive.Preview?.SelectedImage is not null,
        "Menu.GotoWork" => !Workspace.IsBusy && archive.SelectedFolder is not null,
        "Menu.GotoFound" => !Workspace.IsBusy && OwnEmployeeId is > 0,
        "Menu.NewForm" => WorkIdle && !view.CatalogDialogOpen && capabilities.DocumentProperties,
        "Archive.EditWork" or "Archive.EndWork" => CanEditWork,
        "Archive.UndoWork" => CanUseHistory && history?.CanUndo == true,
        "Archive.RedoWork" => CanUseHistory && history?.CanRedo == true,
        "Archive.ClearHistory" => CanUseHistory && history is not null && (history.Undo.Count + history.Redo.Count > 0 || history.IsUncertain),
        "Archive.PreviousPage" => !Workspace.IsBusy && Workspace.Offset > 0,
        "Archive.NextPage" => !Workspace.IsBusy && Workspace.HasMore,
        "Catalog.Grouping" or "Catalog.Filter" or "Menu.Grouping" or "Menu.Filter" => !Workspace.Catalog.IsBusy && !view.CatalogDialogOpen && !view.WorkDialogOpen,
        "Archive.Links" => !Workspace.IsBusy && !view.CatalogDialogOpen && !view.WorkDialogOpen && Workspace.HasDocumentLinks,
        _ => true
    });
    private bool NativeSelectionIdle => !Workspace.IsBusy && !Workspace.IsCardBusy && !view.WorkDialogOpen && !view.NativeOperationOpen &&
        !view.CatalogDialogOpen && OwnEmployeeId is > 0 && Workspace.ReadContext is not null and not SimulatorDocumentContext;
    private void Observe(INotifyPropertyChanged source) { observed.Add(source); source.PropertyChanged += ModelChanged; }
    private void ModelChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (!ReferenceEquals(sender, archive.Messages))
            archive.Messages?.SetDisplayContext(OwnEmployeeId, archive.Preview?.ContentContext, archive.Preview?.SelectedImage);
        Changed();
    }
    private void Changed()
    {
        PropertyChanged?.Invoke(this, new(null)); foreach (var command in commands.Values) command.NotifyCanExecuteChanged();
    }
    /// <summary>Отсоединяет состояние потомков, отклоняет ввод и ожидает собственные задачи команд; не освобождает заимствованные дочерние модели.</summary>
    public async ValueTask DisposeAsync()
    {
        view = view with { Closing = true }; foreach (var source in observed) source.PropertyChanged -= ModelChanged;
        await Task.WhenAll(commands.Values.Select(x => x.DisposeAsync().AsTask()));
    }
}

