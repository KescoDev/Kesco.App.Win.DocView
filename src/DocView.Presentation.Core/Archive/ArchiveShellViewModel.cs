using System.ComponentModel;
using DocView.Domain;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Core;

/// <summary>Available adapters captured by composition; capability never substitutes for provider authorization.</summary>
public sealed record ArchiveShellCapabilities(bool Search, bool DocumentWork, bool WorkBatch, bool Mailing,
    bool Send, bool FolderRules, bool SharedFolders, bool DocumentProperties = false,
    bool NativeImageDelete = false, bool NativeArchiveMutation = false, bool NativeCopy = false,
    bool ElectronicFormPrint = false, bool NativeRecovery = false);

/// <summary>Physical owned-window state reported by the UI adapter; contains no Window or framework object.</summary>
public sealed record ArchiveShellViewState(bool Closing = false, bool WorkDialogOpen = false,
    bool CatalogDialogOpen = false, bool SearchActionBusy = false, bool Initializing = false,
    bool NativeOperationOpen = false, bool NativeCopyReady = false, bool LocalOutputReady = false);

/// <summary>MVVM shell for the shared archive: command availability, observed actions and bound interaction failure.</summary>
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
    /// <summary>Shared observable list/tree/card state, reusable by either UI framework.</summary>
    public ArchiveWorkspaceViewModel Workspace { get; }
    /// <summary>Captures only portable dependencies and begins state observation; does not start database work.</summary>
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
    /// <summary>Registered commands, bounded by the finite shell command catalog.</summary>
    public IReadOnlyDictionary<string, AsyncUiCommand> Commands => commands;
    /// <summary>Current operator inferred from the already-authorized own root, never from UI selection.</summary>
    public int? OwnEmployeeId => archive.Folders.FirstOrDefault(x => x.CanCreate && x.IsRoot)?.Key.EmployeeId;
    private bool WorkIdle => !view.Closing && !view.Initializing && !view.SearchActionBusy && !archive.IsBusy && !view.WorkDialogOpen &&
        history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.ActiveEditor is null;
    private bool FolderIdle => !view.Closing && !view.Initializing && Workspace.IsWork && !view.CatalogDialogOpen && !view.WorkDialogOpen &&
        history?.IsBusy != true && archive.ReadMarks?.IsBusy != true;
    private bool SharedIdle => !view.Closing && !view.Initializing && capabilities.SharedFolders && !view.WorkDialogOpen &&
        !view.CatalogDialogOpen && folders.ActiveEditor is null && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && !Workspace.IsBusy;
    /// <summary>Shared-root reconciliation is available outside conflicting owned workflows.</summary>
    public bool CanUseSharedCommands => SharedIdle;
    /// <summary>Captured work employee for placement navigation; a selected catalog/shared row cannot imply delegation.</summary>
    public int? WorkEmployeeId => Workspace.IsWork && archive.SelectedFolder?.CanManageWork == true ? archive.SelectedFolder.Key.EmployeeId : OwnEmployeeId;
    /// <summary>Batch capability derived from the current authorized work selection and configured write adapter.</summary>
    public bool CanEditWork => CanOpenDocumentWork && capabilities.WorkBatch && archive.SelectedFolder?.CanManageWork == true && Workspace.CaptureWorkSelection().Length > 0;
    /// <summary>Current read-toggle caption; the same policy is reused by the menu and toolbar.</summary>
    public string ReadToggleCaption => Workspace.CaptureWorkSelection().Any(x => !x.IsRead) ? "Отметить прочитанным" : "Отметить непрочитанным";
    /// <summary>Own-root creation remains excluded for substitute/shared contexts.</summary>
    public bool CanCreateFolder => FolderIdle && folders.CanCreate;
    /// <summary>Own non-root rename; active dialogs/history prevent racing mutations.</summary>
    public bool CanRenameFolder => FolderIdle && folders.CanRename;
    /// <summary>Captured own-folder delete capability; server still rechecks current rights.</summary>
    public bool CanDeleteFolder => !view.Closing && !view.Initializing && Workspace.IsWork && !view.WorkDialogOpen && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.CanDelete;
    /// <summary>Captured own-folder move capability.</summary>
    public bool CanMoveFolder => !view.Closing && !view.Initializing && Workspace.IsWork && !view.WorkDialogOpen && history?.IsBusy != true && archive.ReadMarks?.IsBusy != true && folders.CanMove;
    /// <summary>Search is available only for an authenticated own operator and configured search adapter.</summary>
    public bool CanOpenSearch => WorkIdle && !view.CatalogDialogOpen && capabilities.Search && OwnEmployeeId.HasValue;
    /// <summary>Mailing-list manager needs its adapter but not a selected work row.</summary>
    public bool CanOpenMailingLists => WorkIdle && capabilities.Mailing;
    /// <summary>Original database-context sending uses captured archive IDs independently of Work membership.</summary>
    public bool CanOpenSend => CanOpenMailingLists && capabilities.Send && !Workspace.IsBusy && OwnEmployeeId.HasValue &&
        Workspace.CaptureMessageSelection().Length is > 0 and <= 100;
    /// <summary>Work editor is scoped to the actual operator and configured write adapter.</summary>
    public bool CanOpenDocumentWork => WorkIdle && capabilities.DocumentWork && OwnEmployeeId.HasValue;
    /// <summary>One captured document card with a configured property adapter; provider still decides view/edit authority.</summary>
    public bool CanOpenDocumentProperties => WorkIdle && !view.CatalogDialogOpen && !Workspace.IsBusy && capabilities.DocumentProperties &&
        Workspace.SelectedCount == 1 && Workspace.Details is not null && Workspace.ReadContext is not null;
    /// <summary>Read marking is unavailable after uncertain writes until authoritative reconciliation.</summary>
    public bool CanMarkMessages => !view.Closing && !view.Initializing && !archive.IsBusy && archive.ReadMarks is { IsBusy: false, RequiresRefresh: false } &&
        !view.WorkDialogOpen && folders.ActiveEditor is null && history?.IsBusy != true && Workspace.CaptureWorkSelection().Length > 0;
    /// <summary>History serializes with work/read/folder operations independently of navigation context.</summary>
    public bool CanUseHistory => !view.Closing && !view.Initializing && !archive.IsBusy && !view.WorkDialogOpen && history?.IsBusy != true &&
        archive.ReadMarks?.IsBusy != true && folders.ActiveEditor is null;
    /// <summary>Rules remain available for delegated work folders while folder creation stays owner-only.</summary>
    public bool CanOpenFolderRules => FolderIdle && folders.ActiveEditor is null && capabilities.FolderRules &&
        archive.SelectedFolder is { CanManageWork: true, Key.FolderId: not null };
    /// <summary>Only an actual owner edits shared-folder grants.</summary>
    public bool CanOpenOwnerSharedAccess => SharedIdle && Workspace.IsWork && archive.SelectedFolder is { CanCreate: true, Key.FolderId: not null };
    /// <summary>Any authorized shared-folder viewer may inspect membership properties.</summary>
    public bool CanOpenSharedProperties => SharedIdle && Workspace.IsShared && Workspace.Shared?.Selected is not null;
    /// <summary>Membership writes require the current FullAccess grant.</summary>
    public bool CanChangeSharedMembership => CanOpenSharedProperties && Workspace.Shared?.Selected?.Access == SharedFolderAccess.FullAccess;
    /// <summary>Captures work rows in Core before delegating read semantics to the existing queued child ViewModel.</summary>
    public Task MarkSelectedAsync(bool readOnly) => CanMarkMessages ? archive.ReadMarks!.MarkAsync(Workspace.CaptureWorkSelection(), readOnly) : Task.CompletedTask;
    /// <summary>Replays one user action and reconciles the owning navigation; shared history never invokes owner work reads.</summary>
    public async Task ReplayHistoryAsync(bool forward, int count = 1)
    {
        if (!CanUseHistory || history is null || !(forward ? history.CanRedo : history.CanUndo)) return;
        if (!await Workspace.PrepareNavigationAsync()) return;
        if (Workspace.IsShared) { await history.ReplayAsync(forward, count); if (!view.Closing) await Workspace.RefreshAsync(); }
        else await new ArchiveInteractionService(archive).ReplayHistoryAsync(history, forward, count, () => !view.Closing);
        Workspace.ReconcileSelection();
    }
    /// <summary>Applies physical lifetime facts and invalidates derived command policy; no window references are retained.</summary>
    public void UpdateViewState(ArchiveShellViewState value) { view = value; Changed(); }
    /// <summary>Registers one finite command and its UI/navigation adapter; duplicate registration is rejected.</summary>
    public AsyncUiCommand Register(string key, Func<Task> action)
    {
        if (commands.Count >= 128) throw new InvalidOperationException("Shell command capacity exceeded.");
        var command = new AsyncUiCommand((_, _) => action(), logger, _ => CanExecute(key), archive.ShowInteractionFailure);
        commands.Add(key, command); return command;
    }
    /// <summary>Central policy shared by toolbar/menu/key adapters; unknown presentation-only actions are enabled until close.</summary>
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
        "Menu.ArchiveImageOutput" => LocalOutputIdle || NativeSelectionIdle && Workspace.SelectedCount is > 0 and <= 16,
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
        "Menu.Email" => LocalOutputIdle || NativeSelectionIdle && Workspace.SelectedCount > 0,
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
    private bool LocalOutputIdle => view.LocalOutputReady && Workspace.IsExternalFile && !Workspace.IsBusy &&
        !view.WorkDialogOpen && !view.NativeOperationOpen && !view.CatalogDialogOpen && OwnEmployeeId is > 0;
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
    /// <summary>Detaches child state, rejects input and joins owned command tasks; does not dispose borrowed child ViewModels.</summary>
    public async ValueTask DisposeAsync()
    {
        view = view with { Closing = true }; foreach (var source in observed) source.PropertyChanged -= ModelChanged;
        await Task.WhenAll(commands.Values.Select(x => x.DisposeAsync().AsTask()));
    }
}

