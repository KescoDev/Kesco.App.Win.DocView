using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Domain;
using DocView.Application;
using DocView.Infrastructure;

using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Прежняя компоновка основного окна с единым деревом архива и работы и DocGrid рядом с поверхностью документа.</summary>
/// <remarks>
/// Keeps tree/list beside the document surface, but full mandatory legacy composition
/// (menus/toolbars, InfoGrid placements and DocControl sections) remains pending;
/// docs/legacy-ui-composition.md records the source map and acceptance gaps. Owns the model until async close;
/// event-handler Tasks are awaited. Preview changes no files, stored rotations or read marks.
/// </remarks>
internal sealed partial class MainWindow : Window
{
    private readonly ArchiveShellViewModel shell;
    /// <summary>Ненулевой код при ошибке очистки собственных ресурсов; Program сохраняет его после выхода из цикла сообщений.</summary>
    internal int ShutdownExitCode { get; private set; }
    private readonly ArchiveViewModel model;
    private readonly ArchiveWorkspaceViewModel workspace;
    private readonly Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel> lookupFactory;
    private readonly ArchiveInteractionService interactions;
    private readonly IAsyncDisposable logs;
    private readonly ILogger logger;
    private readonly Button refresh, cancel;
    private readonly IncrementalRows59<ArchiveDocumentRow> archiveRows59 = new();
    private IncrementalGrid59? archivePaging59;
    private readonly TextBlock card;
    private readonly IAsyncDisposable? previewResources;
    private readonly IAsyncDisposable? editingResources;
    private DocumentContentSurface? contentSurface;
    private readonly ElectronicFormNavigationService? electronicForms;
    private readonly WebFormConfiguration? webForms;
    private readonly DesktopWebSelectionRuntime? webSelections;
    private readonly ArchiveCopyEvents? copyEvents;
    private bool closing, allowClose;
    private bool fatalShutdown;
    internal bool FatalPageLoading => contentSurface?.IsMainDocumentLoading == true;
    internal string FatalContext => $"Document={model.Preview?.ContentDocumentId};Variant={model.Preview?.SelectedVariant};Page={model.Preview?.PageIndex};Closing={closing};Fatal={fatalShutdown}";
    internal void RequestFatalShutdown()
    {
        Dispatcher.VerifyAccess(); if (fatalShutdown) return;
        fatalShutdown = true; ShutdownExitCode = 1;
        startupLifetime.Cancel(); externalOpenCancellation?.Cancel(); scannerReadCancellation?.Cancel(); workspace.Cancel();
        model.ReadMarks?.CancelPendingWrites(); IsEnabled = false;
        Close();
    }
    private readonly FolderViewModel folderViewModel;
    private readonly Button renameFolder, createFolder, deleteFolder, moveFolder;
    private Window? folderEditor;
    private readonly Func<int, DocumentWorkViewModel>? documentWorkFactory;
    private readonly Button findDocument, workPlaces, editWork, endWork;
    private readonly Button searchDocuments;
    private readonly Func<FoundSearchViewModel>? searchFactory;
    private readonly Func<WorkFolderKey, int[], bool, WorkBatchViewModel>? workBatchFactory;
    private readonly WorkHistoryViewModel? history;
    private readonly Button undoWork, redoWork, clearHistory;
    private readonly TextBlock historyStatus;
    private readonly DataGrid documents;
    private TreeView? navigationTree;
    private bool restoringTreeSelection;
    private bool externalTreeNavigationActive;
    private IAsyncDisposable? workViewModel;
    private Window? workWindow;
    private readonly MessagePane? messagePane;
    private readonly Button? markRead;
    private readonly TextBlock? readStatus;
    private readonly Func<MailingListViewModel>? mailingFactory;
    private readonly Button? mailingLists;
    private readonly Func<WorkFolderKey, int[], MessageSendViewModel>? sendFactory;
    private readonly Button? sendMessage;
    private readonly NotificationCoordinator notifications;
    private readonly INotificationReceiver? notificationSource;
    private readonly NotificationSubscriptionSession? subscriptions;
    private readonly SelectedImageFileObserver? imageFiles;
    private Task? notificationReceiver;
    private bool archiveLoaded;

    /// <summary>Создаёт архивные разделы целиком в C# и связывает с независимым состоянием представления.</summary>
    internal MainWindow(ArchiveViewModel model, bool demo, IAsyncDisposable logs, ILogger logger, IAsyncDisposable? previewResources = null, FolderRenamer? folderRenamer = null, FolderCreator? folderCreator = null, FolderDeleter? folderDeleter = null, FolderMover? folderMover = null, Func<int, DocumentWorkViewModel>? documentWorkFactory = null, Func<WorkFolderKey, int[], bool, WorkBatchViewModel>? workBatchFactory = null, WorkHistoryViewModel? history = null, Func<MailingListViewModel>? mailingFactory = null, Func<WorkFolderKey, int[], MessageSendViewModel>? sendFactory = null,
        ILogger<NotificationQueue>? notificationLogger = null, INotificationReceiver? notificationSource = null, Func<Task>? simulateNotification = null,
        Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscriptionFactory = null, Func<FoundSearchViewModel>? searchFactory = null,
        CatalogViewModel? catalog = null, Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>? lookupFactory = null, SearchResultsViewModel? searchResults = null,
        SourceSearchWorkflow? searchWorkflow = null, IWorkspaceDisplayStore? displayStore = null,
        Func<WorkFolderKey, string, FolderRulesViewModel>? folderRulesFactory = null, SharedFolderService? sharedFolderService = null,
        Func<Action<DatabaseNotification>, SelectedImageFileObserver>? imageFileObserverFactory = null,
        ElectronicFormNavigationService? electronicForms = null, WebFormConfiguration? webForms = null,
        Func<DocumentReadContext, int, Action<DatabaseNotification>, DocumentWindow>? documentWindowFactory = null,
        DesktopWebSelectionRuntime? webSelections = null, ArchiveCopyEvents? copyEvents = null,
        Func<DocumentReadContext, int, Window, DocumentPropertiesWindow>? propertiesWindowFactory = null,
        Func<PreviewViewModel, Window, DocumentSignaturePanelViewModel>? signaturePanelFactory = null,
        Func<DocumentLinkScope, Window, DocumentLinksViewModel>? linkEditorFactory = null,
        Func<ElectronicFormEntryRequest, Window, ElectronicFormWorkflowWindow>? formWorkflowFactory = null,
        IAsyncDisposable? editingResources = null,
        Func<Window, LocalImageOutputWindow>? localOutputFactory = null, FeatureEntryPoints? featureEntries = null,
        NativeDocumentSaveDesktop? nativeSave = null,
        Func<Window, DocumentReadContext, int[], int?, int, ArchiveImageOutputWindow>? archiveOutputFactory = null,
        Func<CapturedMessageDocumentSelection, MessageSendViewModel>? contextSendFactory = null,
        MessageDocumentSelectionController? messageSelectionAuthority = null,
        OperatorLanguageViewModel? language = null, IExternalListProfileStore? externalProfiles = null)
    {
        this.model = model; this.logs = logs; this.logger = logger;
        externalProfileStore = externalProfiles;
        ImageResizeGesture.Attach(this, logger);
        this.electronicForms = electronicForms; this.webForms = webForms;
        this.documentWindowFactory = documentWindowFactory;
        this.webSelections = webSelections;
        this.copyEvents = copyEvents;
        this.propertiesWindowFactory = propertiesWindowFactory;
        this.signaturePanelFactory = signaturePanelFactory;
        this.linkEditorFactory = linkEditorFactory;
        this.formWorkflowFactory = formWorkflowFactory;
        this.localOutputFactory = localOutputFactory;
        this.featureEntries = featureEntries;
        LegacyApplicationIcon.Install(); Icon = LegacyApplicationIcon.Source;
        SourceInitialized += (_, _) => trayIcon ??= new(this, RequestExit);
        this.nativeSave = nativeSave;
        this.archiveOutputFactory = archiveOutputFactory;
        this.language = language;
        display = new(displayStore, logger);
        this.sharedFolderService = sharedFolderService;
        workspace = new(model, catalog ?? throw new ArgumentNullException(nameof(catalog)), searchResults, display, sharedFolderService is null ? null : new SharedFoldersViewModel(sharedFolderService));
        this.lookupFactory = lookupFactory ?? throw new ArgumentNullException(nameof(lookupFactory));
        interactions = new(model);
        this.previewResources = previewResources;
        this.editingResources = editingResources;
        this.documentWorkFactory = documentWorkFactory;
        this.searchFactory = searchFactory;
        this.searchWorkflow = searchWorkflow;
        this.folderRulesFactory = folderRulesFactory;
        this.workBatchFactory = workBatchFactory;
        this.history = history;
        this.mailingFactory = mailingFactory;
        this.sendFactory = sendFactory;
        this.contextSendFactory = contextSendFactory; this.messageSelectionAuthority = messageSelectionAuthority;
        this.notificationSource = notificationSource;
        notifications = new NotificationCoordinator(async (batch, token) =>
        {
            subscriptions?.RequestReconciliation();
            await (await Dispatcher.InvokeAsync(() => ReconcileDocumentViewsAsync(batch, token)));
        }, notificationLogger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationQueue>.Instance);
        subscriptions = subscriptionFactory?.Invoke(hint => PublishDatabaseNotification(hint));
        documentFileObserverFactory = imageFileObserverFactory; imageFiles = imageFileObserverFactory?.Invoke(hint => notifications.Publish(hint));
        if (editingResources is DocumentEditingRuntime editorRuntime)
        {
            editorRuntime.ConfigureDesktop(this, () => documentFileObserverFactory?.Invoke(hint => notifications.Publish(hint)));
            editorRuntime.ViewsChanged += EditingViewsChanged;
        }
        folderViewModel = new(model, folderRenamer, folderCreator, folderDeleter, folderMover);
        shell = new(workspace, model, folderViewModel, history,
            new(searchWorkflow is not null, documentWorkFactory is not null, workBatchFactory is not null,
                mailingFactory is not null, sendFactory is not null || contextSendFactory is not null, folderRulesFactory is not null, sharedFolderService is not null, propertiesWindowFactory is not null,
                NativeImageDelete: NativeImageDeleteFactory is not null, NativeArchiveMutation: NativeArchiveMutationFactory is not null,
                NativeCopy: NativeCopyFactory is not null, ElectronicFormPrint: featureEntries?.NativeElectronicFormPrint is not null,
                NativeRecovery: nativeSave is not null || featureEntries?.NativeImageDeleteRecovery is not null || featureEntries?.NativeArchiveMutationRecovery is not null), logger);
        Title = demo ? "Архив документов — тестовые данные" : "Архив документов";
        Width = 1032; Height = 530; MinWidth = 720; MinHeight = 430;
        LegacyParityVisuals.Dialog(this);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        StateChanged += (_, _) => { if (WindowState != WindowState.Minimized) lastWindowMaximized = WindowState == WindowState.Maximized; };
        DataContext = workspace;
        AutomationProperties.SetAutomationId(this, "DocView.MainWindow");
        simulateNotificationAction = simulateNotification;
        refresh = ActionButton("Обновить (F5)", "Archive.Refresh", async () => { await workspace.RefreshAsync(); archivePaging59?.Retry(); });
        cancel = ActionButton("Отмена (Esc)", "Archive.Cancel", () => { workspace.Cancel(); return Task.CompletedTask; });
        renameFolder = ActionButton("Переименовать папку", "Archive.RenameFolder", OpenRenameAsync);
        folderRulesCommand = ActionButton("Правила папки…", "Archive.FolderRules", OpenFolderRulesAsync);
        sharedAccessCommand = ActionButton("Общий доступ к папке…", "Folder.Share", OpenSharedAccessAsync);
        sharedPropertiesCommand = ActionButton("Свойства общей папки…", "SharedFolder.Properties", () => OpenSharedMembershipAsync(null));
        sharedAddCommand = ActionButton("Добавить в общую папку…", "SharedFolder.Add", () => OpenSharedMembershipAsync(true));
        sharedRemoveCommand = ActionButton("Удалить из общей папки…", "SharedFolder.Remove", () => OpenSharedMembershipAsync(false));
        createFolder = ActionButton("Создать папку", "Archive.CreateFolder", OpenCreateAsync);
        deleteFolder = ActionButton("Удалить папку", "Archive.DeleteFolder", OpenDeleteAsync);
        moveFolder = ActionButton("Переместить папку…", "Archive.MoveFolder", OpenMoveAsync);
        findDocument = ActionButton("Найти по коду…", "Archive.FindDocument", OpenIdSearchAsync);
        workPlaces = ActionButton("Расположения документа…", "Archive.WorkPlaces", () => OpenDocumentWorkAsync(workspace.Details?.DocumentId));
        searchDocuments = ActionButton("Найти документ…", "Archive.SearchFound", OpenSearchAsync);
        editWork = ActionButton("Изменить расположения…", "Archive.EditWork", () => OpenWorkBatchAsync(false));
        endWork = ActionButton("Завершить работу…", "Archive.EndWork", () => OpenWorkBatchAsync(true));
        undoWork = ActionButton("Отменить", "Archive.UndoWork", () => ReplayHistoryAsync(false));
        redoWork = ActionButton("Повторить", "Archive.RedoWork", () => ReplayHistoryAsync(true));
        clearHistory = ActionButton("Очистить историю", "Archive.ClearHistory", () => { history?.Clear(); return Task.CompletedTask; });
        AttachHistoryMenu(undoWork, false); AttachHistoryMenu(redoWork, true);
        if (model.ReadMarks is { } readMarks)
        {
            if (sendFactory is not null || contextSendFactory is not null) sendMessage = ActionButton("Отправить сообщение (F7)…", "Archive.SendMessage", OpenSendAsync);
            if (mailingFactory is not null) mailingLists = ActionButton("Списки рассылки…", "Archive.MailingLists", OpenMailingListsAsync);
            markRead = ActionButton("Отметить прочитанным", "Archive.MarkRead", () => MarkMessagesAsync(false));
            readStatus = new TextBlock { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(readStatus, "Archive.ReadStatus");
            readMarks.PropertyChanged += ModelChanged;
        }
        historyStatus = new TextBlock { Margin = new Thickness(8, 2, 8, 2), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(historyStatus, "Archive.HistoryStatus");
        var tree = navigationTree = new TreeView { Margin = new Thickness(0), BorderBrush = InterfaceBrushes.LightGray };
        if (featureEntries?.ExternalFolders is not null) workspace.ConfigureExternalNavigation([
            new(DocView.Application.LegacyWorkspaceContext.FaxIn, "Входящие факсы", "External.FaxIn"),
            new(DocView.Application.LegacyWorkspaceContext.FaxOut, "Исходящие факсы", "External.FaxOut"),
            new(DocView.Application.LegacyWorkspaceContext.Scaner, "Сканер", "External.Scaner"),
            new(DocView.Application.LegacyWorkspaceContext.SystemFolder, "Папка на диске…", "External.SystemFolder")]);
        AutomationProperties.SetAutomationId(tree, "Archive.Folders");
        tree.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(workspace.Folders)));
        var treeStyle = new Style(typeof(TreeViewItem));
        treeStyle.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(".")));
        treeStyle.Setters.Add(new Setter(HeaderedItemsControl.HeaderTemplateProperty, ArchiveTreeHeader.Create()));
        treeStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(FolderNode.Caption))));
        treeStyle.Setters.Add(new Setter(FontWeightProperty, FontWeights.Normal));
        var unreadFolder = new DataTrigger { Binding = new Binding(nameof(FolderNode.HasUnread)), Value = true };
        unreadFolder.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); treeStyle.Triggers.Add(unreadFolder);
        treeStyle.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(FolderNode.Children))));
        treeStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FolderNode.AutomationId))));
        treeStyle.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(FolderNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        treeStyle.Setters.Add(new Setter(TreeViewItem.IsSelectedProperty, new Binding(nameof(FolderNode.IsSelected)) { Mode = BindingMode.OneWay }));
        tree.Resources[typeof(TreeViewItem)] = treeStyle;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        // Внешние записи являются командами, а не навигацией по выбору. Согласование привязки или фокуса WPF
        // может повторно выбрать контейнер после отказа; только явный ввод
        // может открыть диалог выбора или определить папку сканера.
        tree.PreviewMouseDown += async (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || FindNavigationItem(e.OriginalSource as DependencyObject)?.DataContext is not ExternalNavigationNode external) return;
            // Настроенный сканер является папкой с обычным раскрытием и выбором.
            if (external.Kind == DocView.Application.LegacyWorkspaceContext.Scaner && external.ScannerPath is not null) return;
            e.Handled = true;
            await RunExternalTreeActionAsync(external);
        };
        tree.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Space) ||
                FindNavigationItem(Keyboard.FocusedElement as DependencyObject)?.DataContext is not ExternalNavigationNode external) return;
            if (external.Kind == DocView.Application.LegacyWorkspaceContext.Scaner && external.ScannerPath is not null) return;
            e.Handled = true;
            if (e.IsRepeat) return;
            await RunExternalTreeActionAsync(external);
        };
        tree.SelectedItemChanged += async (_, e) =>
        {
            if (e.NewValue is null || model.IsReconcilingSelection || workspace.IsApplyingState || restoringTreeSelection) return;
            long refusal = workspace.NavigationRefusalVersion; var origin = workspace.ReadContext;
            try
            {
                if (e.NewValue is LocalFileNavigationNode fileNode)
                {
                    if (fileNode.IsDirectory) await RunAsync(() => OpenExternalDirectoryAsync(fileNode.FullPath,
                        IsScannerDirectory(fileNode.FullPath) ? DocView.Domain.IncomingFolderKind.Scanner : DocView.Domain.IncomingFolderKind.SystemFolder));
                    if (!fileNode.IsDirectory)
                    {
                        await RunAsync(() => OpenExternalFileAsync(fileNode.FullPath, startupLifetime.Token));
                        if (!string.Equals(externalFilePath, fileNode.FullPath, StringComparison.OrdinalIgnoreCase)) RestoreTreeSelection(tree, e.OldValue, e.NewValue);
                    }
                    return;
                }
                if (e.NewValue is ExternalNavigationNode { Kind: DocView.Application.LegacyWorkspaceContext.Scaner, ScannerPath: { } scanPath })
                { await RunAsync(() => OpenExternalDirectoryAsync(scanPath, DocView.Domain.IncomingFolderKind.Scanner)); return; }
                if (e.NewValue is ExternalNavigationNode) return;
                if (e.NewValue is SharedFolderNode shared && !shared.IsPlaceholder) { await RunAsync(() => workspace.SelectAsync(shared)); return; }
                if (e.NewValue is SearchNavigationNode found && !found.IsPlaceholder && (!workspace.IsSearch || !ReferenceEquals(workspace.Search?.Selected, found)))
                { await RunAsync(() => SelectSearchNodeAsync(found)); return; }
                if (e.NewValue is FolderNode folder && (!workspace.IsWork || !ReferenceEquals(folder, model.SelectedFolder))) { await RunAsync(() => workspace.SelectAsync(folder)); }
                else if (e.NewValue is CatalogNavigationNode catalogNode && !catalogNode.IsPlaceholder && (!workspace.IsCatalog || workspace.Catalog.Path != catalogNode.Item.Path || workspace.Catalog.Preferences is null)) { await RunAsync(() => workspace.SelectAsync(catalogNode)); }
                else if (e.NewValue is CatalogDocumentNode pinned && !pinned.IsPlaceholder && (!workspace.IsCatalog || workspace.Catalog.ReadContext != new DocumentNodeContext(pinned.DocumentId, pinned.Direction))) { await RunAsync(() => workspace.SelectAsync(pinned)); }
            }
            finally
            {
                if ((e.NewValue is not ExternalNavigationNode || e.NewValue is ExternalNavigationNode { ScannerPath: not null }) && workspace.NavigationRefusalVersion != refusal && origin == workspace.ReadContext)
                    RestoreTreeSelection(tree, e.OldValue, e.NewValue);
            }
        };
        tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(async (_, e) =>
        {
            if (e.OriginalSource is TreeViewItem { DataContext: CatalogNavigationNode node }) await RunAsync(() => workspace.ExpandAsync(node));
            else if (e.OriginalSource is TreeViewItem { DataContext: SharedFolderNode { Folder: null, IsPlaceholder: false } } && workspace.Shared is { } shared) await RunAsync(shared.ExpandAsync);
            else if (e.OriginalSource is TreeViewItem { DataContext: SearchNavigationNode found } && workspace.Search is { } search && !found.Loaded) await RunAsync(() => search.ChildrenAsync(found));
            else if (e.OriginalSource is TreeViewItem { DataContext: CatalogDocumentNode pinned }) await RunAsync(() => workspace.Catalog.ExpandPinnedAsync(pinned));
        }));
        tree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is TreeViewItem item) item.BringIntoView(); }));
        tree.ContextMenuOpening += (_, e) =>
        {
            if (tree.SelectedItem is LocalFileNavigationNode local)
            {
                tree.ContextMenu.Items.Clear();
                if (workspace.Folders.OfType<LocalFileNavigationNode>().Contains(local))
                {
                    var disconnect = new MenuItem { Header = "Отключить папку", IsEnabled = !externalOpening };
                    AutomationProperties.SetAutomationId(disconnect, "External.Directory.Disconnect");
                    disconnect.Click += async (_, _) => await RunAsync(() => DisconnectExternalDirectoryAsync(local));
                    tree.ContextMenu.Items.Add(disconnect);
                }
                e.Handled = tree.ContextMenu.Items.Count == 0; return;
            }
            if (tree.SelectedItem is SharedFolderNode shared) { PrepareSharedFolderMenu(tree.ContextMenu, shared); e.Handled = tree.ContextMenu.Items.Count == 0; return; }
            if (tree.SelectedItem is SearchNavigationNode found && workspace.Search is { } search)
            {
                tree.ContextMenu.Items.Clear();
                if (found.QueryId is null && !found.IsPlaceholder)
                {
                    void Page(string caption, int offset) { var item = new MenuItem { Header = caption }; item.Click += async (_, _) => await RunAsync(() => search.ChildrenAsync(found, offset)); tree.ContextMenu.Items.Add(item); }
                    Page("Обновить запросы", found.Offset);
                    if (found.Offset > 0) Page("Предыдущие запросы", Math.Max(0, found.Offset - 100));
                    if (found.HasMore) Page("Следующие запросы", checked(found.Offset + 100));
                }
                AddSearchNodeActions(tree.ContextMenu, found);
                e.Handled = tree.ContextMenu.Items.Count == 0; return;
            }
            if (tree.SelectedItem is CatalogNavigationNode node)
            { PrepareCatalogContextMenu(tree.ContextMenu, node); e.Handled = tree.ContextMenu.Items.Count == 0; return; }
            if (tree.SelectedItem is CatalogDocumentNode pinned)
            {
                tree.ContextMenu.Items.Clear();
                if (pinned.IsRoot)
                {
                    var remove = new MenuItem { Header = "Удалить из дерева", IsEnabled = workspace.Catalog.CanChangePins };
                    AutomationProperties.SetAutomationId(remove, "Pinned.Remove"); remove.Click += async (_, _) => await RunAsync(() => workspace.Catalog.PinAsync(pinned.DocumentId, false)); tree.ContextMenu.Items.Add(remove);
                }
                e.Handled = tree.ContextMenu.Items.Count == 0; return;
            }
            if (tree.SelectedItem is not FolderNode folder || !folder.CanManageWork) { e.Handled = true; return; }
            tree.ContextMenu.Items.Clear(); tree.ContextMenu.Items.Add(createItem); tree.ContextMenu.Items.Add(renameItem); tree.ContextMenu.Items.Add(deleteItem); tree.ContextMenu.Items.Add(moveItem);
            if (sharedFolderService is not null && folder.CanCreate && folder.Key.FolderId.HasValue) { var share = new MenuItem { Header = "Общий доступ…", IsEnabled = CanOpenOwnerSharedAccess }; AutomationProperties.SetAutomationId(share, "Folder.Share"); share.Click += async (_, _) => await RunAsync(OpenSharedAccessAsync); tree.ContextMenu.Items.Add(share); }
            if (folderRulesFactory is not null && folder.Key.FolderId.HasValue)
            {
                var rules = new MenuItem { Header = "Правила папки…", IsEnabled = CanOpenFolderRules };
                AutomationProperties.SetAutomationId(rules, "Folder.Rules");
                rules.Click += async (_, _) => await RunAsync(OpenFolderRulesAsync); tree.ContextMenu.Items.Add(rules);
            }
        };
        tree.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source)
            {
                var item = FolderItemFromElement(source);
                if (item is not null) item.IsSelected = true;
            }
        };
        renameItem = new MenuItem { Header = "Переименовать…", Command = renameFolder.Command };
        AutomationProperties.SetAutomationId(renameItem, "Folder.Rename");
        createItem = new MenuItem { Header = "Создать папку…", Command = createFolder.Command };
        AutomationProperties.SetAutomationId(createItem, "Folder.Create");
        tree.ContextMenu = new ContextMenu(); tree.ContextMenu.Items.Add(createItem); tree.ContextMenu.Items.Add(renameItem);
        deleteItem = new MenuItem { Header = "Удалить папку…", Command = deleteFolder.Command };
        AutomationProperties.SetAutomationId(deleteItem, "Folder.Delete");
        tree.ContextMenu.Items.Add(deleteItem);
        moveItem = new MenuItem { Header = "Переместить…", Command = moveFolder.Command };
        AutomationProperties.SetAutomationId(moveItem, "Folder.Move"); tree.ContextMenu.Items.Add(moveItem);
        WireFolderDragging(tree);
        var list = new DockPanel { Margin = new Thickness(0) };
        documents = CreateDocumentGrid();
        archivePaging59 = new(documents, () => !closing && !initializingWorkspace && !workspace.IsExternalFile && !workspace.IsBusy && workspace.HasMore,
            () => workspace.Documents.Count, workspace.LoadMoreAsync,
            error => logger.LogWarning(error, "Archive incremental read failed"));
        documents.SelectionChanged += async (_, _) =>
        {
            if (model.IsReconcilingSelection || workspace.IsApplyingState) return;
            if (restoringGridSelection) return;
            var selected = documents.SelectedItems.Cast<ArchiveDocumentRow>().ToArray();
            await RunAsync(() => workspace.SelectDocumentsAsync(selected));
            UpdateState();
        };
        documents.PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.Space && Keyboard.Modifiers == ModifierKeys.None)
            { e.Handled = true; await RunAsync(() => MarkMessagesAsync(true)); }
        };
        WireDocumentContextMenu();
        list.Children.Add(documents);
        card = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 26 };
        AutomationProperties.SetAutomationId(card, "Archive.DocumentCard");
        if (model.Messages is { } messageViewModel)
        {
            messagePane = new MessagePane(messageViewModel, RunAsync);
            messageViewModel.PropertyChanged += ModelChanged;
        }
        Content = CreateLegacyLayout(tree, WrapExternalList(list), WrapExternalViewer(CreatePreviewPane()));
        AttachWorkflowPreferences();
        model.PropertyChanged += ModelChanged;
        workspace.PropertyChanged += ModelChanged;
        if (history is not null) history.PropertyChanged += ModelChanged;
        if (model.Preview is not null) model.Preview.PropertyChanged += ModelChanged;
        Loaded += async (_, _) => await StartWorkspaceAsync();
        Activated += (_, _) => { if (archiveLoaded) UpdateState(); };
        Deactivated += (_, _) => { if (archiveLoaded) UpdateState(); };
        StateChanged += (_, _) => { if (archiveLoaded) UpdateState(); };
        PreviewKeyDown += async (_, e) =>
        {
            if (closing) return;
            if (externalEditor is { } fileEditor)
            {
                if (e.Key == Key.Escape) return; // Полный редактор управляет отменой фрагмента и аннотации.
                if (e.Key == Key.F5) { e.Handled = true; await RunAsync(() => fileEditor.RevalidateAsync(startupLifetime.Token)); return; }
                if (Keyboard.FocusedElement is not TextBoxBase)
                {
                    EditorPageNavigation? direction = (e.Key, Keyboard.Modifiers) switch
                    {
                        (Key.PageDown, ModifierKeys.None) or (Key.N, ModifierKeys.Control) => EditorPageNavigation.Next,
                        (Key.PageUp, ModifierKeys.None) or (Key.B, ModifierKeys.Control) => EditorPageNavigation.Previous,
                        _ => null
                    };
                    if (direction is { } page) { e.Handled = true; await fileEditor.NavigateCommand.ExecuteAsync(page); return; }
                    if (Keyboard.Modifiers == ModifierKeys.Control && e.Key is Key.Z or Key.Y)
                    { e.Handled = true; await (e.Key == Key.Y ? fileEditor.RedoCommand : fileEditor.UndoCommand).ExecuteAsync(); return; }
                }
            }
            if (contentSurface is { } surface && await surface.TryHandlePageNavigationAsync(e)) return;
            if (e.Key == Key.F1 && featureEntries?.NativeHelp is not null) { e.Handled = true; await RunAsync(OpenNativeHelpAsync); return; }
            if (e.Key == Key.F5) { e.Handled = true; await ((AsyncUiCommand)refresh.Command).ExecuteAsync(); }
            if (e.Key == Key.F3) { e.Handled = true; await ((AsyncUiCommand)searchDocuments.Command).ExecuteAsync(); }
            if (e.Key == Key.F4) { e.Handled = true; if (groupingButton?.Command is AsyncUiCommand grouping) await grouping.ExecuteAsync(); }
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; if (filterButton?.Command is AsyncUiCommand filter) await filter.ExecuteAsync(); }
            if (e.Key == Key.Escape)
            {
                // Встроенный редактор управляет отменой фрагмента и аннотации, включая фокус панели инструментов.
                if (contentSurface?.InlineEditorHasKeyboardFocus == true) return;
                e.Handled = true;
                // Предварительная маршрутизация окна предшествует дочернему обработчику жеста; Escape не должен очищать его документ или кадр.
                if (contentSurface?.TryCancelStampPlacement() != true) workspace.Cancel();
            }
            if (e.Key == Key.F7) { e.Handled = true; if (sendMessage?.Command is AsyncUiCommand send) await send.ExecuteAsync(); }
            if (TryExecuteDocumentListShortcut60(e.Key, Keyboard.Modifiers)) { e.Handled = true; return; }
            if (e.Key == Key.W && Keyboard.Modifiers == ModifierKeys.Control)
            { e.Handled = true; if (shell.Commands.TryGetValue("Menu.NewWindow", out var command)) await command.ExecuteAsync(); }
            if (Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBoxBase && e.Key is Key.Z or Key.Y)
            { if (contentSurface?.InlineEditorHasKeyboardFocus == true) return; e.Handled = true; await ((AsyncUiCommand)(e.Key == Key.Y ? redoWork : undoWork).Command).ExecuteAsync(); }
        };
        UpdateState();
    }

    /// <summary>Создаёт виртуализированную рабочую таблицу только для чтения с серверным порядком между страницами.</summary>
    private DataGrid CreateDocumentGrid()
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = true,
            SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            RowHeaderWidth = 0,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal
        };
        AutomationProperties.SetAutomationId(grid, "Archive.Documents");
        InitializeListWait(grid);
        // Отделяем ограниченную страницу данных от области просмотра: повторно используемые контейнеры
        // создаются по требованию, без кэша невидимых строк и внешнего ScrollViewer.
        ScrollViewer.SetCanContentScroll(grid, true);
        VirtualizingPanel.SetIsVirtualizing(grid, true);
        VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(grid, new VirtualizationCacheLength(0));
        grid.ItemsSource = archiveRows59.Items;
        grid.Columns.Add(ArchiveReadStateColumn.Create());
        void Column(string header, string property, int width, string? format = null) => grid.Columns.Add(new DataGridTextColumn
        { Header = header, SortMemberPath = property, Binding = new Binding(property) { StringFormat = format }, Width = width });
        Column("Название", nameof(WorkDocument.Title), 210); Column("Тип", nameof(WorkDocument.TypeName), 110);
        Column("Номер", nameof(WorkDocument.Number), 90); Column("Дата", nameof(WorkDocument.DocumentDate), 95, "dd.MM.yyyy");
        Column("Сообщение", nameof(WorkDocument.MessageAt), 135, "dd.MM.yyyy HH:mm");
        Column("Проведено", nameof(WorkDocument.AccountingMarks), 70); Column("Описание", nameof(WorkDocument.Description), 220);
        Column("Код", nameof(WorkDocument.DocumentId), 80);
        foreach (var column in grid.Columns)
        {
            var header = new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            header.Setters.Add(new Setter(Control.BackgroundProperty, InterfaceBrushes.Control));
            header.Setters.Add(new Setter(Control.ForegroundProperty, InterfaceBrushes.ControlText));
            header.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, "Archive.Column." + column.SortMemberPath)); column.HeaderStyle = header;
        }
        DocumentColumnHeaderMenu60.Install(grid, column => column.SortMemberPath == nameof(WorkDocument.DocumentId),
            CaptureColumns, ResetHeaderColumns60, () => !closing && displayReady && !workspace.IsExternalFile);
        grid.Sorting += async (_, e) => { e.Handled = true; if (Enum.TryParse<DocumentSortField>(e.Column.SortMemberPath, out var field)) await RunAsync(() => workspace.SortByAsync(field)); };
        grid.ColumnReordered += (_, _) => CaptureColumns();
        grid.PreviewMouseLeftButtonUp += (_, _) => CaptureColumns();
        var rows = new Style(typeof(DataGridRow));
        rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(ArchiveDocumentRow.AutomationId))));
        var unread = new DataTrigger { Binding = new Binding(nameof(WorkDocument.IsRead)), Value = false };
        unread.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); rows.Triggers.Add(unread); grid.RowStyle = rows;
        return grid;
    }

    private Button ActionButton(string caption, string id, Func<Task> action)
    {
        string name = id switch
        {
            "Archive.PreviousPage" => "Предыдущая страница списка",
            "Archive.NextPage" => "Следующая страница списка",
            "Preview.Previous" => "Предыдущая страница документа",
            "Preview.Next" => "Следующая страница документа",
            "Preview.First" => "Первая страница документа",
            "Preview.Last" => "Последняя страница документа",
            "Preview.ZoomIn" => "Увеличить масштаб",
            "Preview.ZoomOut" => "Уменьшить масштаб",
            _ => caption
        };
        bool iconOnly = caption is "◀" or "▶" or "+" or "−";
        var button = new Button { Content = CommandIcons.Content(id, caption, iconOnly), ToolTip = name, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 5, 0) };
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button, name);
        button.Command = shell.Register(id, action);
        return button;
    }
    private static TextBlock BoundText(string property, string id)
    {
        var text = new TextBlock(); text.SetBinding(TextBlock.TextProperty, new Binding(property));
        AutomationProperties.SetAutomationId(text, id); return text;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (ReferenceEquals(sender, workspace))
        {
            restoringGridSelection = true;
            try { archiveRows59.Set(workspace.Documents); }
            finally { restoringGridSelection = false; }
            if (documentPeople is { } people && (people.Context != workspace.ReadContext || workspace.Details?.DocumentId != people.DocumentId))
            { people.Cancel(); if (documents.ContextMenu is { } menu) menu.IsOpen = false; }
            subscriptions?.SelectDocument(workspace.Details?.DocumentId);
            UpdateDocumentSubscriptions();
            if (!workspace.IsWork && !ReferenceEquals(lastGridPage, workspace.Documents))
            {
                lastGridPage = workspace.Documents; restoringGridSelection = true;
                try
                {
                    documents.SelectedItems.Clear(); foreach (var row in workspace.VisibleSelection) documents.SelectedItems.Add(row);
                    if (workspace.VisibleSelection.Count == 0 && workspace.Details is { } details && workspace.Documents.FirstOrDefault(x => x.DocumentId == details.DocumentId) is { } current) documents.SelectedItem = current;
                }
                finally { restoringGridSelection = false; }
            }
        }
        if (ReferenceEquals(sender, model) && e.PropertyName == nameof(model.Documents) && model.IsReconcilingSelection)
        {
            documents.SelectedItems.Clear(); var ids = model.SelectedWorkItemIds.ToHashSet();
            restoringGridSelection = true;
            try { foreach (var row in workspace.Documents.Where(d => d.Work is { } work && ids.Contains(work.WorkItemId))) documents.SelectedItems.Add(row); }
            finally { restoringGridSelection = false; }
        }
        UpdateState();
    }
    private void UpdateState()
    {
        WakeOverlays();
        foreach (var child in documentWindows.Values.ToArray()) child.SetMessageDisplayActor(closing ? null : shell.OwnEmployeeId);
        contentSurface?.InlineEditor?.SetInteractionBlocked(closing || workspace.IsPreparingNavigation ||
            workWindow is not null || nativeSaveBusy || NativeCommandIsOpen || catalogDialog is not null || folderEditor is not null || history?.IsBusy == true);
        if (contentSurface is not null) contentSurface.IsEnabled = !nativeSaveBusy && !externalOpening;
        if (externalEditorSurface is not null) externalEditorSurface.IsEnabled = !externalOpening;
        if (navigationTree is not null) navigationTree.IsEnabled = !initializingWorkspace && !workspace.IsPreparingNavigation && (!externalOpening || selectingDirectory);
        if (archiveList is not null) archiveList.IsEnabled = !externalOpening;
        if (externalFileList is not null) externalFileList.IsEnabled = !externalOpening;
        if (documents is not null) documents.IsEnabled = !initializingWorkspace && !workspace.IsPreparingNavigation && !externalOpening;
        archivePaging59?.Update((workspace.ReadContext, workspace.Sort));
        if (externalFolder is { } folder59) externalPaging59?.Update((folder59, folder59.Sort));
        ApplyDisplayProfile();
        listWait?.SetLoading(workspace.IsBusy || workspace.IsCardBusy || scannerReadCancellation is not null);
        externalListWait?.SetLoading(externalOpening || externalFolderPaging);
        SyncVisibleSelection();
        shell.UpdateViewState(new(closing, workWindow is not null || nativeSaveBusy || NativeCommandIsOpen || externalOpening, catalogDialog is not null, searchActionBusy,
            Initializing: initializingWorkspace, NativeOperationOpen: NativeCommandIsOpen, NativeCopyReady: NativeCopyReady));
        UpdateMessageNoticeActor();
        AdmitMenuWork60();
        UpdateDocumentNotificationAvailability61();
        if (deferredRootRefresh && RootCanReconcile && !workspace.IsBusy && !workspace.IsCardBusy)
        { deferredRootRefresh = false; notifications.RequestReconciliation(); }
        model.ReadMarks?.SetSuspended(closing || !workspace.IsWork || folderViewModel.ActiveEditor is not null || workWindow is not null || history?.IsBusy == true);
        if (markRead is not null)
        {
            markRead.Content = shell.ReadToggleCaption;
            readStatus!.Text = model.ReadMarks!.Status;
        }
        undoWork.ToolTip = history?.Undo.FirstOrDefault()?.Caption; redoWork.ToolTip = history?.Redo.FirstOrDefault()?.Caption;
        historyStatus.Text = history?.IsBusy == true ? "Выполняется действие истории…" : history?.Status ?? "";
        cancel.Visibility = cancel.IsEnabled ? Visibility.Visible : Visibility.Collapsed;
        if (activeStatus is not null) activeStatus.Text = model.ReadMarks?.IsBusy == true ? model.ReadMarks.Status :
            history?.IsBusy == true || history?.IsUncertain == true ? history.Status : workspace.Status;
        if (readStatus is not null) readStatus.ToolTip = readStatus.Text;
        if (activeStatus is not null && workspace.Catalog.PinnedSettingsWarning.Length > 0) activeStatus.Text += " · " + workspace.Catalog.PinnedSettingsWarning;
        if (activeStatus is not null && workspace.SelectedCount > 0) activeStatus.Text += $" · Выбрано: {workspace.SelectedCount}";
        historyStatus.ToolTip = historyStatus.Text;
        if (externalFilePath is not null) card.Text = externalFilePath;
        else if (workspace.IsCardBusy) card.Text = "Загрузка реквизитов…";
        else if (workspace.Details is { } d) card.Text = $"{d.Title} · {d.Number} · {d.DocumentDate:dd.MM.yyyy} · #{d.DocumentId}";
        else card.Text = "Выберите документ в списке слева.";
        if (lastMessageVisibility != model.Messages?.IsVisible)
        { lastMessageVisibility = model.Messages?.IsVisible; ApplyMessagePlacement(); }
        UpdatePreview();
        ApplyRightPaneSelection();
    }

    /// <summary>Создаёт поверхность страницы и навигацию только просмотра; декодирование остаётся за интерфейсом приложения.</summary>
    private FrameworkElement CreatePreviewPane()
    {
        if (model.Preview is null)
        { workspace.ConfigureNavigationGuard(PrepareMainContentNavigationAsync, logger); return new TextBlock { Text = "Просмотр документа недоступен." }; }
        contentSurface = new(model.Preview, logger, electronicForms, webForms?.AllowedOrigins, webForms?.Fallback,
            mainWindow: true, signaturePanel: signaturePanelFactory?.Invoke(model.Preview, this),
            stampEntryFactory: editingResources is DocumentEditingRuntime editing ? surface => editing.CreateStampEntry(model.Preview, this, surface) : null,
            embeddedRuntime: editingResources as DocumentEditingRuntime, hostCommands: true);
        contentSurface.OverlayReadinessChanged += OverlayReadinessChanged;
        if (contentSurface.InlineEditor is { } pane)
        { workspace.ConfigureNavigationGuard(PrepareMainContentNavigationAsync, logger); pane.PropertyChanged += ModelChanged; }
        else workspace.ConfigureNavigationGuard(PrepareMainContentNavigationAsync, logger);
        return contentSurface;
    }

    private void UpdatePreview()
    {
        imageFiles?.Select(closing ? null : model.Preview?.ContentContext, closing ? null : model.Preview?.SelectedImage);
        contentSurface?.Render();
    }

    private bool CanRenameFolder() => shell.CanRenameFolder;

    /// <summary>Фиксирует папку до показа собственного немодального редактора; успешная запись меняет только её название в дереве.</summary>
    private async Task OpenRenameAsync()
    {
        if (!CanRenameFolder() || !await workspace.PrepareNavigationAsync() || !CanRenameFolder()) return;
        var edit = folderViewModel.BeginRename();
        folderEditor = new FolderNameWindow(edit, logger: logger) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderViewModel.CompleteAsync(edit));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
        return;
    }

    private bool CanCreateFolder() => shell.CanCreateFolder;

    /// <summary>Сопоставляет системные обычные жесты и перетаскивание с Ctrl тому же зафиксированному контроллеру, что диалог назначения.</summary>
    /// <remarks>DragDrop only tracks the user's gesture; database work starts asynchronously after it returns. Foreign/process data is rejected.</remarks>
    private void WireFolderDragging(TreeView tree)
    {
        Point? origin = null; FolderNode? source = null;
        FolderMoveViewModel? drag = null; WorkFolderKey? destination = null; FolderMoveKind kind = default;
        tree.AllowDrop = true;
        tree.ToolTip = "Перетащите папку внутрь другой. Ctrl + перетаскивание — перед папкой.";
        FolderNode? NodeAt(object original) => original is DependencyObject element ? FolderItemFromElement(element)?.DataContext as FolderNode : null;
        tree.PreviewMouseLeftButtonDown += (_, e) => { origin = e.GetPosition(tree); source = NodeAt(e.OriginalSource); };
        tree.PreviewMouseLeftButtonUp += (_, _) => { origin = null; source = null; };
        tree.PreviewMouseMove += async (_, e) =>
        {
            if (origin is not Point start || e.LeftButton != MouseButtonState.Pressed || drag is not null || closing) return;
            var delta = e.GetPosition(tree) - start;
            if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            origin = null;
            if (!workspace.IsWork || catalogDialog is not null || workWindow is not null || history?.IsBusy == true || model.ReadMarks?.IsBusy == true || !folderViewModel.CanMove || source?.Key != model.SelectedFolder?.Key) return;
            await RunAsync(async () =>
            {
                if (!await workspace.PrepareNavigationAsync() || !folderViewModel.CanMove) return;
                var operation = folderViewModel.BeginMove(); drag = operation; destination = null; UpdateState();
                try
                {
                    DragDrop.DoDragDrop(tree, new DataObject(typeof(FolderMoveViewModel), operation), DragDropEffects.Move);
                    if (!closing && destination is { } target) await operation.ConfirmAsync(target, kind);
                }
                finally
                {
                    drag = null;
                    await folderViewModel.CompleteAsync(operation);
                    if (!closing && operation.Error.Length > 0) model.ShowFolderOperationError(operation.Error);
                    UpdateState();
                }
            });
        };
        void DragTarget(DragEventArgs e, bool drop)
        {
            var target = NodeAt(e.OriginalSource);
            var mode = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? FolderMoveKind.Before : FolderMoveKind.Into;
            bool allowed = !closing && drag is not null && e.Data.GetDataPresent(typeof(FolderMoveViewModel)) &&
                ReferenceEquals(e.Data.GetData(typeof(FolderMoveViewModel)), drag) && target is not null && drag.CanMoveTo(target.Key, mode);
            e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true;
            if (drop && allowed) { destination = target!.Key; kind = mode; }
        }
        tree.DragOver += (_, e) => DragTarget(e, false); tree.Drop += (_, e) => DragTarget(e, true);
    }

    /// <summary>Находит ближайший вложенный элемент, а не контейнер корня сотрудника, напрямую принадлежащий TreeView.</summary>
    private static TreeViewItem? FolderItemFromElement(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null;
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
            if (current is TreeViewItem item) return item;
        return null;
    }

    /// <summary>Открывает доступное представление назначения зафиксированного источника; контроллер владеет записью и сверкой.</summary>
    private async Task OpenMoveAsync()
    {
        if (closing || !workspace.IsWork || catalogDialog is not null || workWindow is not null || history?.IsBusy == true || model.ReadMarks?.IsBusy == true || !folderViewModel.CanMove) return;
        if (!await workspace.PrepareNavigationAsync() || !folderViewModel.CanMove) return;
        var operation = folderViewModel.BeginMove();
        folderEditor = new FolderMoveWindow(operation) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderViewModel.CompleteAsync(operation));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
    }

    /// <summary>Показывает пассивное подтверждение зафиксированной цели; контроллер владеет удалением и сверкой.</summary>
    private async Task OpenDeleteAsync()
    {
        if (closing || !workspace.IsWork || workWindow is not null || catalogDialog is not null || history?.IsBusy == true || model.ReadMarks?.IsBusy == true || !folderViewModel.CanDelete) return;
        if (!await workspace.PrepareNavigationAsync() || !folderViewModel.CanDelete) return;
        var operation = folderViewModel.BeginDelete();
        folderEditor = new FolderDeleteWindow(operation) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderViewModel.CompleteAsync(operation));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
    }

    /// <summary>Однократно фиксирует назначение; подтверждённое создание выбирает нового потомка даже при навигации во время записи.</summary>
    private async Task OpenCreateAsync()
    {
        if (!CanCreateFolder() || !await workspace.PrepareNavigationAsync() || !CanCreateFolder()) return;
        var edit = folderViewModel.BeginCreate();
        folderEditor = new FolderNameWindow(edit, create: true, logger: logger) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderViewModel.CompleteAsync(edit));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
        return;
    }

    private int? OwnEmployeeId => shell.OwnEmployeeId;
    private bool CanOpenMailingLists => shell.CanOpenMailingLists;
    private bool CanOpenSearch => shell.CanOpenSearch;
    private bool CanOpenSend => !messageSelectionPreparing && shell.CanOpenSend;
    /// <summary>Передаёт зафиксированный выбор общему контроллеру и владеет асинхронным сроком окна составления сообщения.</summary>
    private async Task OpenSendAsync()
    {
        if (!CanOpenSend) return;
        if (contextSendFactory is not null && messageSelectionAuthority is not null)
        { await (messagePreparationTask = OpenContextSendAsync()); return; }
        if (!workspace.IsWork || !await workspace.PrepareNavigationAsync() || !CanOpenSend) return;
        var source = model.SelectedFolder!.Key;
        var context = await interactions.PrepareCapturedSendAsync(source, CapturedDocuments());
        if (closing || workWindow is not null || !workspace.IsWork || model.SelectedFolder?.Key != context.Source) return;
        var operation = sendFactory!(context.Source, context.Documents.ToArray()); operation.ConfigurePersonalMessages(display.Current.Layout.PersonMessage);
        workViewModel = operation; workWindow = new MessageSendWindow(operation, CreateConfiguredMailingList) { Owner = this };
        workWindow.Closed += async (_, _) =>
        {
            await operation.DisposeAsync(); workWindow = null; workViewModel = null;
            if (!closing) await RunAsync(async () =>
            {
                await interactions.CompleteSendAsync(context, operation); workspace.ReconcileSelection();
                if (workspace.IsWork && model.SelectedFolder?.Key == context.Source && context.Documents.Count == 1) workspace.AdoptCurrentDocument();
            }); UpdateState();
        };
        workWindow.Show(); UpdateState();
    }
    /// <summary>Владеет независимым управлением списками и его контроллером очереди на время жизни окна.</summary>
    private Task OpenMailingListsAsync()
    {
        if (!CanOpenMailingLists) return Task.CompletedTask;
        var operation = CreateConfiguredMailingList(); workViewModel = operation; workWindow = new MailingListWindow(operation) { Owner = this };
        workWindow.Closed += async (_, _) => { await operation.DisposeAsync(); workWindow = null; workViewModel = null; UpdateState(); };
        workWindow.Show(); UpdateState(); return Task.CompletedTask;
    }
    /// <summary>Фиксирует текущий выбор источника между страницами; устаревшие контейнеры интерфейса не перенаправляют набор после навигации.</summary>
    private int[] CapturedDocumentIds() => CapturedDocuments().Select(x => x.DocumentId).Distinct().ToArray();
    private bool CanOpenDocumentWork => shell.CanOpenDocumentWork;
    private WorkDocument[] CapturedDocuments() => workspace.CaptureWorkSelection();
    private bool CanMarkMessages => shell.CanMarkMessages;
    /// <summary>Фиксирует текущий выбор для контроллера; пробел только читает, панель переключает по наличию любой непрочитанной строки.</summary>
    private Task MarkMessagesAsync(bool readOnly) => shell.MarkSelectedAsync(readOnly);

    /// <summary>Открывает контроллер набора очереди с неизменными идентификаторами документов и сверяет владельца после любой попытки записи.</summary>
    private Task batchPreparationTask = Task.CompletedTask;
    private Task OpenWorkBatchAsync(bool ending) => batchPreparationTask = OpenWorkBatchCoreAsync(ending);
    private async Task OpenWorkBatchCoreAsync(bool ending)
    {
        if (!shell.CanEditWork || !await workspace.PrepareNavigationAsync() || !shell.CanEditWork) return;
        var ids = CapturedDocumentIds();
        bool unread = CapturedDocuments().Any(row => !row.IsRead);
        var operation = workBatchFactory!(model.SelectedFolder!.Key, ids, ending); workViewModel = operation;
        if (ending && messagePreferences?.Current is { DeleteConfirm: false } settings && (settings.ReadOnEndWork != 2 || !unread))
        {
            try
            {
                operation.ReadMessages = settings.ReadOnEndWork == 0;
                await operation.LoadAsync();
                if (!closing) await operation.ApplyAsync();
            }
            finally
            {
                await operation.DisposeAsync();
                if (ReferenceEquals(workViewModel, operation)) workViewModel = null;
                if (!closing && operation.RequiresOwnerRefresh) await RunAsync(workspace.RefreshAsync);
                UpdateState();
            }
            return;
        }
        workWindow = new WorkBatchWindow(operation, logger, messagePreferences?.Current?.ReadOnEndWork ?? 2) { Owner = this };
        workWindow.Closed += async (_, _) =>
        {
            await operation.DisposeAsync(); workWindow = null; workViewModel = null;
            if (!closing && operation.RequiresOwnerRefresh) await RunAsync(workspace.RefreshAsync);
            UpdateState();
        };
        workWindow.Show(); UpdateState();
    }

    /// <summary>Фиксирует код или открывает пустой поиск; контроллер владеет действиями документов и сверкой владельца.</summary>
    private async Task OpenDocumentWorkAsync(int? documentId)
    {
        if (!CanOpenDocumentWork || !await workspace.PrepareNavigationAsync() || !CanOpenDocumentWork) return;
        var operation = documentWorkFactory!(shell.WorkEmployeeId!.Value); workViewModel = operation;
        var view = new DocumentWorkWindow(operation, documentId, logger) { Owner = this }; workWindow = view;
        var lifetime = new OwnedWindowLifetime(() => view.Completion, view.CloseOwnedAsync,
            () => operation.RequiresOwnerRefresh, refresh =>
            {
                ownedWorkRefreshRequired |= refresh;
                if (ReferenceEquals(workWindow, view)) workWindow = null;
                if (ReferenceEquals(workViewModel, operation)) workViewModel = null;
            }, RefreshOwnedWorkAsync, UpdateState);
        documentWorkLifetime = lifetime; documentWorkObservation = ObserveDocumentWorkAsync(lifetime);
        try { view.Show(); }
        catch { await CloseDocumentWorkAsync(lifetime); throw; }
        UpdateState();
    }

    /// <summary>Наблюдает задачи событий платформы; ожидаемые архивные ошибки уже представлены моделью.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        if (closing) return;
        try { using var route = listWait?.Route(); await action(); }
        catch (OperationCanceledException) when (closing) { logger.LogDebug("Presentation action cancelled by shutdown"); }
        catch (Exception error) { logger.LogError(error, "Presentation action failed: {ExceptionType}", error.GetType().Name); model.ShowInteractionFailure(); }
    }

    private bool CanUseHistory => shell.CanUseHistory;
    /// <summary>Повторяет зафиксированные прежние записи и обновляет текущий контекст навигации даже после неопределённого результата.</summary>
    private async Task ReplayHistoryAsync(bool forward, int count = 1)
    {
        await shell.ReplayHistoryAsync(forward, count); UpdateState();
    }
    /// <summary>Предоставляет прежний множественный выбор отмены и повтора через доступное контекстное меню; элемент включает все более новые записи.</summary>
    private void AttachHistoryMenu(Button button, bool forward)
    {
        button.ContextMenu = new ContextMenu();
        button.ContextMenuOpening += (_, e) =>
        {
            if (!CanUseHistory || history is null) { e.Handled = true; return; }
            button.ContextMenu.Items.Clear(); var entries = forward ? history.Redo : history.Undo;
            for (int i = 0; i < entries.Count; i++)
            {
                int count = i + 1; var item = new MenuItem { Header = $"{count}. {entries[i].Caption}" };
                AutomationProperties.SetAutomationId(item, $"History.{(forward ? "Redo" : "Undo")}.{count}");
                item.Click += async (_, _) => await RunAsync(() => ReplayHistoryAsync(forward, count)); button.ContextMenu.Items.Add(item);
            }
        };
    }

    /// <summary>Отменяет собственные загрузки и завершает диагностику до разрешения окончательного закрытия окна.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true;
        if (!explicitExit && !fatalShutdown && !systemEnding)
        { WindowState = WindowState.Minimized; return; }
        explicitExit = false;
        if (closing) return;
        FlushLayoutCapture();
        closing = true; IsEnabled = false;
        try
        {
            using var externalCloseLimit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            externalOpenCancellation?.Cancel();
            scannerStartupLifetime.Cancel();
            scannerReadCancellation?.Cancel();
            await scannerStartupTask.WaitAsync(externalCloseLimit.Token);
            try { await scannerReadTask.WaitAsync(externalCloseLimit.Token); }
            catch (Exception error) when (!externalCloseLimit.IsCancellationRequested)
            { logger.LogWarning(error,"Failed scanner enumeration drained during shutdown"); }
            await ExternalFileOpenDrain.WaitAsync(externalOpenTask, externalCloseLimit.Token);
            try { await filePropertiesPreparation60.WaitAsync(externalCloseLimit.Token); }
            catch (Exception error) when (!externalCloseLimit.IsCancellationRequested)
            { logger.LogWarning(error, "File properties preparation drained before editor shutdown"); }
            await filePropertiesOperation60.WaitAsync(externalCloseLimit.Token);
            if (!await CloseExternalFileAsync(externalCloseLimit.Token)) { if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return; }
            archivePaging59?.Dispose();
            externalPaging59?.Dispose();
            await DisposeScannerWatchesAsync();
            if (externalFolder is not null) { await externalFolder.DisposeAsync(); externalFolder = null; }
        }
        catch (Exception error)
        { logger.LogWarning("External file close failed: {ExceptionType}", error.GetType().Name); if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return; }
        if (nativeSave is not null)
        {
            try { await nativeSave.CloseWindowsAsync(); }
            catch (Exception error)
            {
                logger.LogWarning("Native save window drain requires retry: {ExceptionType}", error.GetType().Name);
                if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return;
            }
        }
        // Отказ от закрытия изменённого документа должен предшествовать отмене рабочей области, транспортов и повторно используемых дочерних ресурсов.
        if (!fatalShutdown && editingResources is DocumentEditingRuntime editorRuntime)
        {
            try
            {
                using var reviewDeadline = new CancellationTokenSource(TimeSpan.FromMinutes(3));
                var decision = await editorRuntime.PrepareShutdownAsync(reviewDeadline.Token);
                if (!decision.Allowed) { if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return; }
            }
            catch (Exception error)
            {
                logger.LogWarning("Editor shutdown review failed with {ExceptionType}", error.GetType().Name);
                if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return;
            }
        }
        // Сохраняем родителя, пока локальный вывод владеет изолированными неуправляемыми ресурсами.
        if (localOutputWindow is { } outputWindow)
        {
            try { await outputWindow.CloseOwnedAsync(); }
            catch (Exception error)
            {
                logger.LogWarning("Local output shutdown requires retry: {ExceptionType}", error.GetType().Name);
                if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return;
            }
        }
        try { await CloseFeatureWindowsAsync(); }
        catch (Exception error)
        {
            logger.LogWarning("Feature shutdown requires retry: {ExceptionType}", error.GetType().Name);
            if (fatalShutdown) return; closing = false; IsEnabled = true; UpdateState(); return;
        }
        launches?.BeginShutdown();
        shell.UpdateViewState(new(Closing: true)); startupLifetime.Cancel(); workspace.Cancel();
        StopSavedQueryRefresh();
        StopMessageNotices();
        model.ReadMarks?.CancelPendingWrites();
        var shutdownWatch = System.Diagnostics.Stopwatch.StartNew();
        logger.LogInformation(new EventId(1010, "ApplicationShutdownStarted"), "Main window shutdown started");
        try
        {
            try { await messagePreparationTask; } catch (OperationCanceledException) { }
            if (menuWork60 is not null) await menuWork60.DisposeAsync();
            try { await batchPreparationTask; } catch (OperationCanceledException) { }
            notifications.SetEnabled(false);
            if (imageFiles is not null) await imageFiles.DisposeAsync();
            if (subscriptions is not null) await subscriptions.DisposeAsync();
            if (notificationSource is not null)
            {
                // Ошибка приёма наблюдается собственной задачей; освобождение по-прежнему освобождает сокет.
                try { await notificationSource.DisposeAsync(); } catch (Exception error) { logger.LogWarning("Notification transport close: {ErrorType}", error.GetType().Name); }
                if (notificationReceiver is not null) await notificationReceiver;
            }
            await notifications.DisposeAsync();
            foreach (var picker in documentPickers.Keys.ToArray())
                try { await picker.CloseOwnedAsync(); } catch (Exception error) { logger.LogWarning(error, "Owned document picker close failed"); }
            foreach (var child in documentWindows.Values.ToArray())
                try { await child.CloseOwnedAsync(); } catch (Exception error) { logger.LogWarning("Owned child close failed: {ExceptionType}", error.GetType().Name); }
            if (documentPeople is { } people) { await people.DisposeAsync(); documentPeople = null; }
            if (catalogDialog is CurrentOrganizationWindow organization) await organization.CloseOwnedAsync();
            else if (catalogDialog is LookupWindow picker) await picker.CloseOwnedAsync();
            else if (catalogDialog is CatalogShareWindow sharing) await sharing.CloseOwnedAsync();
            else if (catalogDialog is DocumentLinksWindow links) await links.CloseOwnedAsync();
            else catalogDialog?.Close();
            logger.LogDebug("Main window notification shutdown completed");
            if (documentWorkLifetime is { } documentWork) await CloseDocumentWorkAsync(documentWork);
            if (workWindow is MessageSendWindow composer) await composer.CloseOwnedAsync();
            else if (workWindow is IOwnedLookupWindow ownedSearch) await ownedSearch.CloseOwnedAsync();
            else if (workViewModel is { } work) { await work.DisposeAsync(); workWindow?.Close(); }
            await barcodeOperation;
            await messageNoticeOperation;
            if (launches is not null) await launches.DisposeAsync();
            logger.LogDebug("Main window child workflow shutdown completed");
            // Панели подписей заимствуют общую историю; ожидаем их завершения до закрытия истории или реестра предпросмотра.
            try { await nativeCopyOperation; }
            catch (OperationCanceledException) when (startupLifetime.IsCancellationRequested) { }
            catch (Exception error) { logger.LogError(error, "Captured native copy did not complete before parent shutdown"); }
            if (contentSurface?.InlineEditor is { } pane) pane.PropertyChanged -= ModelChanged;
            if (contentSurface is not null) { contentSurface.OverlayReadinessChanged -= OverlayReadinessChanged; await contentSurface.DisposeAsync(); }
            await shell.DisposeAsync();
            if (model.ReadMarks is { } reads) { await reads.DisposeAsync(); reads.PropertyChanged -= ModelChanged; }
            if (folderEditor is { } editor) { editor.IsEnabled = false; await folderViewModel.DisposeAsync(); editor.Close(); }
            else await folderViewModel.DisposeAsync();
            if (history is not null) { await history.DisposeAsync(); history.PropertyChanged -= ModelChanged; }
            if (columnsWindow is { } columns) await columns.CloseOwnedAsync();
            if (languageWindow is { } languageDialog) await languageDialog.CloseOwnedAsync();
            if (language is not null) await language.DisposeAsync();
            await CloseOperatorPreferencesAsync();
            await savedQueryRefreshTask;
            await display.DisposeAsync();
            if (externalProfileBinding is not null) await externalProfileBinding.DisposeAsync();
            await DisposeTypedFormMenus60Async();
            await workspace.DisposeAsync(); workspace.PropertyChanged -= ModelChanged;
            await model.DisposeAsync(); model.PropertyChanged -= ModelChanged;
            if (model.Messages is not null) model.Messages.PropertyChanged -= ModelChanged;
            messagePane?.Dispose();
            if (model.Preview is not null) model.Preview.PropertyChanged -= ModelChanged;
            if (previewResources is not null) await previewResources.DisposeAsync();
            if (editingResources is DocumentEditingRuntime drainedEditors) drainedEditors.ViewsChanged -= EditingViewsChanged;
            if (nativeSave is not null) await nativeSave.DisposeAsync();
            if (editingResources is not null) await editingResources.DisposeAsync();
            DisposeListWait();
            copyEvents?.Dispose();
            if (webSelections is not null) await webSelections.DisposeAsync();
            if (workspaceStartup is not null) await workspaceStartup;
            scannerStartupLifetime.Dispose();
            startupLifetime.Dispose();
            logger.LogInformation(new EventId(1011, "ApplicationResourcesDrained"),
                "Application resources drained in {ElapsedMs} ms", shutdownWatch.ElapsedMilliseconds);
        }
        catch (Exception error) { ShutdownExitCode = 1; logger.LogCritical(new EventId(1012, "ApplicationShutdownFailure"), error, "Application resource shutdown failed"); }
        finally
        {
            await logs.DisposeAsync();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
    }

    /// <summary>Владеет необязательной задачей приёма стенда; ошибка транспорта сохраняет доступность периодического чтения достоверных данных.</summary>
    private async Task ReceiveNotificationsAsync()
    {
        try { await notificationSource!.RunAsync(hint => PublishDatabaseNotification(hint), default); }
        catch (Exception error) { logger.LogWarning("Notification transport failed ({ErrorType}); control reconciliation remains enabled", error.GetType().Name); }
    }
}

