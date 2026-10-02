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

using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Legacy main-window composition with one archive/work tree and DocGrid beside the document surface.</summary>
/// <remarks>
/// Keeps tree/list beside the document surface, but full mandatory legacy composition
/// (menus/toolbars, InfoGrid placements and DocControl sections) remains pending;
/// docs/legacy-ui-composition.md records the source map and acceptance gaps. Owns the model until async close;
/// event-handler Tasks are awaited. Preview changes no files, stored rotations or read marks.
/// </remarks>
internal sealed partial class MainWindow : Window
{
    private readonly ArchiveViewModel model;
    private readonly ArchiveWorkspaceController workspace;
    private readonly Func<LookupKind,string,LookupValueFormat,bool,LookupController> lookupFactory;
    private readonly ArchiveInteractionController interactions;
    private readonly IAsyncDisposable logs;
    private readonly ILogger logger;
    private readonly Button refresh, cancel, previous, next;
    private readonly TextBlock card;
    private readonly IAsyncDisposable? previewResources;
    private Image? pageImage;
    private TextBlock? pageStatus;
    private ScrollViewer? imageScroll;
    private Button? pagePrevious, pageNext, pageRotate, zoomIn, zoomOut;
    private Button? pageFirst, pageLast, pageGo;
    private TextBox? pageNumber;
    private DocView.Imaging.Contracts.PageFrame? displayedFrame;
    private bool closing, allowClose;
    private readonly FolderController folderController;
    private readonly Button renameFolder, createFolder, deleteFolder, moveFolder;
    private Window? folderEditor;
    private readonly Func<int, DocumentWorkController>? documentWorkFactory;
    private readonly Button findDocument, workPlaces, editWork, endWork;
    private readonly Button searchDocuments;
    private readonly Func<FoundSearchController>? searchFactory;
    private readonly Func<WorkFolderKey,int[],bool,WorkBatchController>? workBatchFactory;
    private readonly WorkHistoryController? history;
    private readonly Button undoWork,redoWork,clearHistory;
    private readonly TextBlock historyStatus;
    private readonly DataGrid documents;
    private IAsyncDisposable? workController;
    private Window? workWindow;
    private readonly MessagePane? messagePane;
    private readonly Button? markRead;
    private readonly TextBlock? readStatus;
    private readonly Func<MailingListController>? mailingFactory;
    private readonly Button? mailingLists;
    private readonly Func<WorkFolderKey,int[],MessageSendController>? sendFactory;
    private readonly Button? sendMessage;
    private readonly NotificationController notifications;
    private readonly INotificationReceiver? notificationSource;
    private readonly NotificationSubscriptionSession? subscriptions;
    private Task? notificationReceiver;
    private bool archiveLoaded;

    /// <summary>Builds the archive sections entirely in C# and wires them to the independent presentation state.</summary>
    internal MainWindow(ArchiveViewModel model, bool demo, IAsyncDisposable logs, ILogger logger, IAsyncDisposable? previewResources = null, FolderRenamer? folderRenamer = null, FolderCreator? folderCreator = null, FolderDeleter? folderDeleter = null, FolderMover? folderMover = null, Func<int, DocumentWorkController>? documentWorkFactory = null, Func<WorkFolderKey,int[],bool,WorkBatchController>? workBatchFactory = null, WorkHistoryController? history=null, Func<MailingListController>? mailingFactory=null,Func<WorkFolderKey,int[],MessageSendController>? sendFactory=null,
        ILogger<NotificationQueue>? notificationLogger = null, INotificationReceiver? notificationSource = null, Func<Task>? simulateNotification = null,
        Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscriptionFactory = null, Func<FoundSearchController>? searchFactory = null,
        CatalogController? catalog = null, Func<LookupKind,string,LookupValueFormat,bool,LookupController>? lookupFactory = null, SearchResultsController? searchResults = null,
        SourceSearchWorkflow? searchWorkflow = null, IWorkspaceDisplayStore? displayStore = null,
        Func<WorkFolderKey,string,FolderRulesController>? folderRulesFactory = null,SharedFolderService? sharedFolderService=null)
    {
        this.model = model; this.logs = logs; this.logger = logger;
        display=new(displayStore,logger);
        this.sharedFolderService=sharedFolderService;
        workspace=new(model,catalog??throw new ArgumentNullException(nameof(catalog)),searchResults,display,sharedFolderService is null?null:new SharedFoldersController(sharedFolderService));
        this.lookupFactory=lookupFactory??throw new ArgumentNullException(nameof(lookupFactory));
        interactions = new(model);
        this.previewResources = previewResources;
        this.documentWorkFactory = documentWorkFactory;
        this.searchFactory = searchFactory;
        this.searchWorkflow = searchWorkflow;
        this.folderRulesFactory = folderRulesFactory;
        this.workBatchFactory = workBatchFactory;
        this.history=history;
        this.mailingFactory=mailingFactory;
        this.sendFactory=sendFactory;
        this.notificationSource = notificationSource;
        notifications = new NotificationController(async (batch, token) =>
        {
            subscriptions?.RequestReconciliation();
            await (await Dispatcher.InvokeAsync(() => workspace.ReconcileExternalAsync(batch,token)));
        }, notificationLogger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationQueue>.Instance);
        subscriptions = subscriptionFactory?.Invoke(hint => notifications.Publish(hint));
        folderController = new(model, folderRenamer, folderCreator, folderDeleter, folderMover);
        Title = demo ? "Архив документов — тестовые данные" : "Архив документов";
        Width = 1032; Height = 530; MinWidth = 720; MinHeight = 350;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowState = WindowState.Maximized;
        DataContext = workspace;
        AutomationProperties.SetAutomationId(this, "DocView.MainWindow");
        simulateNotificationAction=simulateNotification;
        refresh = ActionButton("Обновить (F5)", "Archive.Refresh", workspace.RefreshAsync);
        cancel = ActionButton("Отмена (Esc)", "Archive.Cancel", () => { workspace.Cancel(); return Task.CompletedTask; });
        renameFolder = ActionButton("Переименовать папку", "Archive.RenameFolder", OpenRenameAsync);
        folderRulesCommand = ActionButton("Правила папки…", "Archive.FolderRules", OpenFolderRulesAsync);
        sharedAccessCommand=ActionButton("Общий доступ к папке…","Folder.Share",OpenSharedAccessAsync);
        sharedPropertiesCommand=ActionButton("Свойства общей папки…","SharedFolder.Properties",()=>OpenSharedMembershipAsync(null));
        sharedAddCommand=ActionButton("Добавить в общую папку…","SharedFolder.Add",()=>OpenSharedMembershipAsync(true));
        sharedRemoveCommand=ActionButton("Удалить из общей папки…","SharedFolder.Remove",()=>OpenSharedMembershipAsync(false));
        createFolder = ActionButton("Создать папку", "Archive.CreateFolder", OpenCreateAsync);
        deleteFolder = ActionButton("Удалить папку", "Archive.DeleteFolder", OpenDeleteAsync);
        moveFolder = ActionButton("Переместить папку…", "Archive.MoveFolder", OpenMoveAsync);
        findDocument = ActionButton("Найти по коду…", "Archive.FindDocument", OpenIdSearchAsync);
        workPlaces = ActionButton("Расположения документа…", "Archive.WorkPlaces", () => OpenDocumentWorkAsync(workspace.Details?.DocumentId));
        searchDocuments = ActionButton("Найти документ…", "Archive.SearchFound", OpenSearchAsync);
        editWork=ActionButton("Изменить расположения…","Archive.EditWork",()=>OpenWorkBatchAsync(false));
        endWork=ActionButton("Завершить работу…","Archive.EndWork",()=>OpenWorkBatchAsync(true));
        undoWork=ActionButton("Отменить","Archive.UndoWork",()=>ReplayHistoryAsync(false));
        redoWork=ActionButton("Повторить","Archive.RedoWork",()=>ReplayHistoryAsync(true));
        clearHistory=ActionButton("Очистить историю","Archive.ClearHistory",()=>{history?.Clear();return Task.CompletedTask;});
        AttachHistoryMenu(undoWork,false);AttachHistoryMenu(redoWork,true);
        if(model.ReadMarks is {} readMarks)
        {
            if(sendFactory is not null)sendMessage=ActionButton("Отправить сообщение (F7)…","Archive.SendMessage",OpenSendAsync);
            if(mailingFactory is not null)mailingLists=ActionButton("Списки рассылки…","Archive.MailingLists",OpenMailingListsAsync);
            markRead=ActionButton("Отметить прочитанным","Archive.MarkRead",()=>MarkMessagesAsync(false));
            readStatus=new TextBlock {Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            AutomationProperties.SetAutomationId(readStatus,"Archive.ReadStatus");
            readMarks.PropertyChanged+=ModelChanged;
        }
        historyStatus=new TextBlock{Margin=new Thickness(8,2,8,2),TextWrapping=TextWrapping.Wrap};
        AutomationProperties.SetAutomationId(historyStatus,"Archive.HistoryStatus");
        var tree = new TreeView { Margin = new Thickness(0), BorderBrush = Brushes.LightGray };
        AutomationProperties.SetAutomationId(tree, "Archive.Folders");
        tree.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(workspace.Folders)));
        var treeStyle = new Style(typeof(TreeViewItem));
        treeStyle.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(nameof(FolderNode.Caption))));
        treeStyle.Setters.Add(new Setter(FontWeightProperty, FontWeights.Normal));
        var unreadFolder = new DataTrigger { Binding = new Binding(nameof(FolderNode.HasUnread)), Value = true };
        unreadFolder.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); treeStyle.Triggers.Add(unreadFolder);
        treeStyle.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(FolderNode.Children))));
        treeStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FolderNode.AutomationId))));
        treeStyle.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(FolderNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        treeStyle.Setters.Add(new Setter(TreeViewItem.IsSelectedProperty, new Binding(nameof(FolderNode.IsSelected)) { Mode = BindingMode.OneWay }));
        tree.Resources[typeof(TreeViewItem)] = treeStyle;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        tree.SelectedItemChanged += async (_, e) =>
        {
            if(model.IsReconcilingSelection||workspace.IsApplyingState)return;
            if(e.NewValue is SharedFolderNode shared&&!shared.IsPlaceholder){await RunAsync(()=>workspace.SelectAsync(shared));return;}
            if(e.NewValue is SearchNavigationNode found&&!found.IsPlaceholder&&(!workspace.IsSearch||!ReferenceEquals(workspace.Search?.Selected,found)))
            {await RunAsync(()=>SelectSearchNodeAsync(found));return;}
            if(e.NewValue is FolderNode folder && (!workspace.IsWork||!ReferenceEquals(folder,model.SelectedFolder)))await RunAsync(()=>workspace.SelectAsync(folder));
            else if(e.NewValue is CatalogNavigationNode catalogNode&&!catalogNode.IsPlaceholder&&(!workspace.IsCatalog||workspace.Catalog.Path!=catalogNode.Item.Path||workspace.Catalog.Preferences is null))await RunAsync(()=>workspace.SelectAsync(catalogNode));
            else if(e.NewValue is CatalogDocumentNode pinned&&!pinned.IsPlaceholder&&(!workspace.IsCatalog||workspace.Catalog.ReadContext!=new DocumentNodeContext(pinned.DocumentId,pinned.Direction)))await RunAsync(()=>workspace.SelectAsync(pinned));
        };
        tree.AddHandler(TreeViewItem.ExpandedEvent,new RoutedEventHandler(async(_,e)=>
        {if(e.OriginalSource is TreeViewItem {DataContext:CatalogNavigationNode node})await RunAsync(()=>workspace.ExpandAsync(node));
         else if(e.OriginalSource is TreeViewItem {DataContext:SharedFolderNode {Folder:null,IsPlaceholder:false}}&&workspace.Shared is {} shared)await RunAsync(shared.ExpandAsync);
         else if(e.OriginalSource is TreeViewItem {DataContext:SearchNavigationNode found}&&workspace.Search is {} search&&!found.Loaded)await RunAsync(()=>search.ChildrenAsync(found));
         else if(e.OriginalSource is TreeViewItem {DataContext:CatalogDocumentNode pinned})await RunAsync(()=>workspace.Catalog.ExpandPinnedAsync(pinned));}));
        tree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is TreeViewItem item) item.BringIntoView(); }));
        tree.ContextMenuOpening += (_, e) =>
        {
            if(tree.SelectedItem is SharedFolderNode shared){PrepareSharedFolderMenu(tree.ContextMenu,shared);e.Handled=tree.ContextMenu.Items.Count==0;return;}
            if(tree.SelectedItem is SearchNavigationNode found&&workspace.Search is {} search)
            {
                tree.ContextMenu.Items.Clear();
                if(found.QueryId is null&&!found.IsPlaceholder)
                {
                    void Page(string caption,int offset){var item=new MenuItem{Header=caption};item.Click+=async(_,_)=>await RunAsync(()=>search.ChildrenAsync(found,offset));tree.ContextMenu.Items.Add(item);}
                    Page("Обновить запросы",found.Offset);
                    if(found.Offset>0)Page("Предыдущие запросы",Math.Max(0,found.Offset-100));
                    if(found.HasMore)Page("Следующие запросы",checked(found.Offset+100));
                }
                AddSearchNodeActions(tree.ContextMenu, found);
                e.Handled=tree.ContextMenu.Items.Count==0;return;
            }
            if(tree.SelectedItem is CatalogNavigationNode node)
            {PrepareCatalogContextMenu(tree.ContextMenu,node);e.Handled=tree.ContextMenu.Items.Count==0;return;}
            if(tree.SelectedItem is CatalogDocumentNode pinned)
            {
                tree.ContextMenu.Items.Clear();
                if(pinned.IsRoot){var remove=new MenuItem{Header="Удалить из дерева",IsEnabled=workspace.Catalog.CanChangePins};
                    AutomationProperties.SetAutomationId(remove,"Pinned.Remove");remove.Click+=async(_,_)=>await RunAsync(()=>workspace.Catalog.PinAsync(pinned.DocumentId,false));tree.ContextMenu.Items.Add(remove);}
                e.Handled=tree.ContextMenu.Items.Count==0;return;
            }
            if (tree.SelectedItem is not FolderNode folder || !folder.CanManageWork) { e.Handled = true; return; }
            tree.ContextMenu.Items.Clear();tree.ContextMenu.Items.Add(createItem);tree.ContextMenu.Items.Add(renameItem);tree.ContextMenu.Items.Add(deleteItem);tree.ContextMenu.Items.Add(moveItem);
            ((MenuItem)tree.ContextMenu.Items[0]).IsEnabled = CanCreateFolder();
            ((MenuItem)tree.ContextMenu.Items[1]).IsEnabled = CanRenameFolder();
            ((MenuItem)tree.ContextMenu.Items[2]).IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && folderController.CanDelete;
            ((MenuItem)tree.ContextMenu.Items[3]).IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && folderController.CanMove;
            if(sharedFolderService is not null&&folder.CanCreate&&folder.Key.FolderId.HasValue){var share=new MenuItem{Header="Общий доступ…",IsEnabled=CanOpenOwnerSharedAccess};AutomationProperties.SetAutomationId(share,"Folder.Share");share.Click+=async(_,_)=>await RunAsync(OpenSharedAccessAsync);tree.ContextMenu.Items.Add(share);}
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
        renameItem = new MenuItem { Header = "Переименовать…" };
        renameItem.Click += async (_, _) => await RunAsync(OpenRenameAsync);
        createItem = new MenuItem { Header = "Создать папку…" };
        createItem.Click += async (_, _) => await RunAsync(OpenCreateAsync);
        tree.ContextMenu = new ContextMenu(); tree.ContextMenu.Items.Add(createItem); tree.ContextMenu.Items.Add(renameItem);
        deleteItem = new MenuItem { Header = "Удалить папку…" };
        deleteItem.Click += async (_, _) => await RunAsync(OpenDeleteAsync);
        tree.ContextMenu.Items.Add(deleteItem);
        moveItem = new MenuItem { Header = "Переместить…" };
        moveItem.Click += async (_, _) => await RunAsync(OpenMoveAsync); tree.ContextMenu.Items.Add(moveItem);
        WireFolderDragging(tree);
        var list = new DockPanel { Margin = new Thickness(0) };
        var pager = new StackPanel { Orientation = Orientation.Horizontal };
        previous = ActionButton("◀", "Archive.PreviousPage", () => workspace.PageAsync(-1));
        next = ActionButton("▶", "Archive.NextPage", () => workspace.PageAsync(1));
        pager.Children.Add(previous); pager.Children.Add(next);
        DockPanel.SetDock(pager, Dock.Bottom); list.Children.Add(pager);
        documents = CreateDocumentGrid();
        documents.SelectionChanged += async (_, _) =>
        {
            if(model.IsReconcilingSelection||workspace.IsApplyingState)return;
            if(restoringGridSelection)return;
            var selected=documents.SelectedItems.Cast<ArchiveDocumentRow>().ToArray();
            await RunAsync(() => workspace.SelectDocumentsAsync(selected));
            UpdateState();
        };
        documents.PreviewKeyDown+=async(_,e)=>
        {
            if(e.Key==Key.Space && Keyboard.Modifiers==ModifierKeys.None)
            {e.Handled=true;await RunAsync(()=>MarkMessagesAsync(true));}
        };
        WireDocumentContextMenu();
        list.Children.Add(documents);
        card = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 26 };
        AutomationProperties.SetAutomationId(card, "Archive.DocumentCard");
        if (model.Messages is { } messageController)
        {
            messagePane = new MessagePane(messageController, RunAsync);
            messageController.PropertyChanged += ModelChanged;
        }
        Content=CreateLegacyLayout(tree,list,CreatePreviewPane());
        model.PropertyChanged += ModelChanged;
        workspace.PropertyChanged += ModelChanged;
        if(history is not null)history.PropertyChanged+=ModelChanged;
        if (model.Preview is not null) model.Preview.PropertyChanged += ModelChanged;
        Loaded += async (_, _) => await RunAsync(async()=>
        {
            await InitializeDisplayAsync();
            if(model.ReadMarks is {} reads)await reads.InitializeAsync();await model.RefreshAsync();
            await workspace.Catalog.LoadPinnedAsync();
            if (closing) return;
            archiveLoaded = true;
            subscriptions?.RequestReconciliation();
            if (notificationSource is not null) notificationReceiver = ReceiveNotificationsAsync();
            UpdateState();
        });
        Activated += (_, _) => { if (archiveLoaded) UpdateState(); };
        Deactivated += (_, _) => notifications.SetEnabled(false);
        StateChanged += (_, _) => { if (archiveLoaded) UpdateState(); };
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5) { e.Handled = true; if (folderController.ActiveEditor is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true) await RunAsync(workspace.RefreshAsync); }
            if (e.Key == Key.F3) {e.Handled=true;await RunAsync(OpenSearchAsync);}
            if (e.Key == Key.F4) {e.Handled=true;await RunAsync(OpenCatalogGroupingAsync);}
            if(e.Key==Key.F&&Keyboard.Modifiers==ModifierKeys.Control){e.Handled=true;await RunAsync(OpenCatalogFilterAsync);}
            if (e.Key == Key.Escape) { e.Handled = true; workspace.Cancel(); }
            if(e.Key==Key.F7){e.Handled=true;await RunAsync(OpenSendAsync);}
            if(Keyboard.Modifiers==ModifierKeys.Control && Keyboard.FocusedElement is not TextBoxBase && e.Key is Key.Z or Key.Y)
            {e.Handled=true;await RunAsync(()=>ReplayHistoryAsync(e.Key==Key.Y));}
        };
        UpdateState();
    }

    /// <summary>Creates the virtualized, read-only work grid with server-controlled ordering across pages.</summary>
    private DataGrid CreateDocumentGrid()
    {
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            CanUserDeleteRows = false, CanUserSortColumns = true, SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.FullRow, EnableRowVirtualization = true, EnableColumnVirtualization = true,
            HeadersVisibility = DataGridHeadersVisibility.Column, RowHeaderWidth = 0, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal };
        AutomationProperties.SetAutomationId(grid, "Archive.Documents");
        // Keep the bounded data page separate from its viewport: recycled containers
        // are created on demand, with no offscreen row cache or outer ScrollViewer.
        ScrollViewer.SetCanContentScroll(grid, true);
        VirtualizingPanel.SetIsVirtualizing(grid, true);
        VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(grid, new VirtualizationCacheLength(0));
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(workspace.Documents)));
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Прочитан", SortMemberPath=nameof(DocumentSortField.IsRead), Binding = new Binding(nameof(WorkDocument.IsRead)) { Mode = BindingMode.OneWay }, Width = 65 });
        void Column(string header, string property, int width, string? format = null) => grid.Columns.Add(new DataGridTextColumn
        { Header = header, SortMemberPath=property, Binding = new Binding(property) { StringFormat = format }, Width = width });
        Column("Название", nameof(WorkDocument.Title), 210); Column("Тип", nameof(WorkDocument.TypeName), 110);
        Column("Номер", nameof(WorkDocument.Number), 90); Column("Дата", nameof(WorkDocument.DocumentDate), 95, "dd.MM.yyyy");
        Column("Сообщение", nameof(WorkDocument.MessageAt), 135, "dd.MM.yyyy HH:mm");
        Column("Проведено", nameof(WorkDocument.AccountingMarks), 70); Column("Описание", nameof(WorkDocument.Description), 220);
        Column("Код", nameof(WorkDocument.DocumentId), 80);
        foreach(var column in grid.Columns)
        {
            var header=new Style(typeof(System.Windows.Controls.Primitives.DataGridColumnHeader));
            header.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,"Archive.Column."+column.SortMemberPath));column.HeaderStyle=header;
        }
        grid.Sorting+=async(_,e)=>{e.Handled=true;if(Enum.TryParse<DocumentSortField>(e.Column.SortMemberPath,out var field))await RunAsync(()=>workspace.SortByAsync(field));};
        grid.ColumnReordered+=(_,_)=>CaptureColumns();
        grid.PreviewMouseLeftButtonUp+=(_,_)=>CaptureColumns();
        var rows = new Style(typeof(DataGridRow));
        rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(ArchiveDocumentRow.AutomationId))));
        var unread = new DataTrigger { Binding = new Binding(nameof(WorkDocument.IsRead)), Value = false };
        unread.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); rows.Triggers.Add(unread); grid.RowStyle = rows;
        return grid;
    }

    private Button ActionButton(string caption, string id, Func<Task> action)
    {
        string name=id switch
        {
            "Archive.PreviousPage"=>"Предыдущая страница списка", "Archive.NextPage"=>"Следующая страница списка",
            "Preview.Previous"=>"Предыдущая страница документа", "Preview.Next"=>"Следующая страница документа",
            "Preview.First"=>"Первая страница документа", "Preview.Last"=>"Последняя страница документа",
            "Preview.ZoomIn"=>"Увеличить масштаб", "Preview.ZoomOut"=>"Уменьшить масштаб", _=>caption
        };
        bool iconOnly=caption is "◀" or "▶" or "+" or "−";
        var button = new Button { Content = CommandIcons.Content(id,caption,iconOnly), ToolTip=name, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 5, 0) };
        AutomationProperties.SetAutomationId(button, id);
        AutomationProperties.SetName(button,name);
        button.Click += async (_, _) => await RunAsync(action);
        return button;
    }
    private static TextBlock BoundText(string property, string id)
    {
        var text = new TextBlock(); text.SetBinding(TextBlock.TextProperty, new Binding(property));
        AutomationProperties.SetAutomationId(text, id); return text;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if(ReferenceEquals(sender,workspace))
        {
            if(documentPeople is {} people&&(people.Context!=workspace.ReadContext||workspace.Details?.DocumentId!=people.DocumentId))
            {people.Cancel();if(documents.ContextMenu is {} menu)menu.IsOpen=false;}
            subscriptions?.SelectDocument(workspace.Details?.DocumentId);
            if(!workspace.IsWork&&!ReferenceEquals(lastGridPage,workspace.Documents))
            {
                lastGridPage=workspace.Documents;restoringGridSelection=true;
                try{documents.SelectedItems.Clear();foreach(var row in workspace.VisibleSelection)documents.SelectedItems.Add(row);
                    if(workspace.VisibleSelection.Count==0&&workspace.Details is {} details&&workspace.Documents.FirstOrDefault(x=>x.DocumentId==details.DocumentId) is {} current)documents.SelectedItem=current;}
                finally{restoringGridSelection=false;}
            }
        }
        if(ReferenceEquals(sender,model) && e.PropertyName==nameof(model.Documents) && model.IsReconcilingSelection)
        {
            documents.SelectedItems.Clear();var ids=model.SelectedWorkItemIds.ToHashSet();
            restoringGridSelection=true;
            try{foreach(var row in workspace.Documents.Where(d=>d.Work is {} work&&ids.Contains(work.WorkItemId)))documents.SelectedItems.Add(row);}
            finally{restoringGridSelection=false;}
        }
        UpdateState();
    }
    private void UpdateState()
    {
        ApplyDisplayProfile();
        SyncVisibleSelection();
        notifications.SetAvailability(archiveLoaded && IsActive && WindowState != WindowState.Minimized && !closing
            && folderController.ActiveEditor is null && catalogDialog is null && workWindow is null
            && history?.IsBusy != true && model.ReadMarks?.IsBusy != true,workspace.IsBusy||workspace.IsCardBusy);
        model.ReadMarks?.SetSuspended(closing || !workspace.IsWork || folderController.ActiveEditor is not null || workWindow is not null || history?.IsBusy==true);
        refresh.IsEnabled = !closing && !workspace.IsBusy && folderController.ActiveEditor is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true;
        if(markRead is not null)
        {
            markRead.IsEnabled=CanMarkMessages;
            markRead.Content=CapturedDocuments().Any(d=>!d.IsRead) ? "Отметить прочитанным" : "Отметить непрочитанным";
            readStatus!.Text=model.ReadMarks!.Status;
        }
        renameFolder.IsEnabled = CanRenameFolder();
        folderRulesCommand.IsEnabled = CanOpenFolderRules;
        sharedAccessCommand.IsEnabled=CanOpenOwnerSharedAccess;sharedPropertiesCommand.IsEnabled=CanOpenSharedProperties;
        sharedAddCommand.IsEnabled=CanChangeSharedMembership;sharedRemoveCommand.IsEnabled=CanChangeSharedMembership&&workspace.CaptureSharedSelection().Length is >0 and <=100;
        if(mailingLists is not null)mailingLists.IsEnabled=CanOpenMailingLists;
        if(sendMessage is not null)sendMessage.IsEnabled=CanOpenSend;
        createFolder.IsEnabled = CanCreateFolder();
        deleteFolder.IsEnabled = !closing && workspace.IsWork && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanDelete;
        moveFolder.IsEnabled = !closing && workspace.IsWork && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanMove;
        findDocument.IsEnabled = CanOpenSearch;
        searchDocuments.IsEnabled = CanOpenSearch;
        workPlaces.IsEnabled = CanOpenDocumentWork && workspace.Details is not null;
        editWork.IsEnabled=endWork.IsEnabled=CanOpenDocumentWork && workBatchFactory is not null && model.SelectedFolder?.CanManageWork==true && CapturedDocumentIds().Length>0;
        undoWork.IsEnabled=CanUseHistory && history?.CanUndo==true;redoWork.IsEnabled=CanUseHistory && history?.CanRedo==true;
        clearHistory.IsEnabled=CanUseHistory && history is not null && (history.Undo.Count+history.Redo.Count>0 || history.IsUncertain);
        undoWork.ToolTip=history?.Undo.FirstOrDefault()?.Caption;redoWork.ToolTip=history?.Redo.FirstOrDefault()?.Caption;
        historyStatus.Text=history?.IsBusy==true ? "Выполняется действие истории…" : history?.Status ?? "";
        cancel.IsEnabled = !closing && (workspace.IsBusy || workspace.IsCardBusy || model.Preview?.IsBusy == true || model.Messages?.IsBusy == true || model.ReadMarks?.IsBusy==true);
        cancel.Visibility=cancel.IsEnabled?Visibility.Visible:Visibility.Collapsed;
        previous.IsEnabled = !closing && !workspace.IsBusy && workspace.Offset > 0;
        next.IsEnabled = !closing && !workspace.IsBusy && workspace.HasMore;
        if(groupingButton is not null)groupingButton.IsEnabled=!closing&&!workspace.Catalog.IsBusy&&catalogDialog is null&&workWindow is null;
        if(filterButton is not null)filterButton.IsEnabled=groupingButton?.IsEnabled==true;
        if(linksButton is not null)linksButton.IsEnabled=!closing&&!workspace.IsBusy&&catalogDialog is null&&workWindow is null&&workspace.HasDocumentLinks;
        if(activeStatus is not null)activeStatus.Text=model.ReadMarks?.IsBusy==true?model.ReadMarks.Status:
            history?.IsBusy==true||history?.IsUncertain==true?history.Status:workspace.Status;
        if(readStatus is not null)readStatus.ToolTip=readStatus.Text;
        if(activeStatus is not null&&workspace.Catalog.PinnedSettingsWarning.Length>0)activeStatus.Text+=" · "+workspace.Catalog.PinnedSettingsWarning;
        if(activeStatus is not null&&workspace.SelectedCount>0)activeStatus.Text+=$" · Выбрано: {workspace.SelectedCount}";
        historyStatus.ToolTip=historyStatus.Text;
        if (workspace.IsCardBusy) card.Text = "Загрузка реквизитов…";
        else if (workspace.Details is { } d)card.Text=$"{d.Title} · {d.Number} · {d.DocumentDate:dd.MM.yyyy} · #{d.DocumentId}";
        else card.Text = "Выберите документ в списке слева.";
        if(lastMessageVisibility!=model.Messages?.IsVisible)
        {lastMessageVisibility=model.Messages?.IsVisible;ApplyMessagePlacement();}
        UpdatePreview();
    }

    /// <summary>Builds the page surface and view-only navigation; decoding stays behind the application port.</summary>
    private FrameworkElement CreatePreviewPane()
    {
        var pane = new DockPanel { Margin = new Thickness(6), Background = Brushes.WhiteSmoke };
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 5) };
        var preview = model.Preview;
        pageFirst = ActionButton("|◀", "Preview.First", () => preview?.GoToBoundaryAsync(false) ?? Task.CompletedTask);
        pagePrevious = ActionButton("◀", "Preview.Previous", () => preview?.ChangePageAsync(-1) ?? Task.CompletedTask);
        pageNext = ActionButton("▶", "Preview.Next", () => preview?.ChangePageAsync(1) ?? Task.CompletedTask);
        pageLast = ActionButton("▶|", "Preview.Last", () => preview?.GoToBoundaryAsync(true) ?? Task.CompletedTask);
        pageNumber = new TextBox { Width = 52, MaxLength = 10, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 5, 0), ToolTip = "Номер страницы" };
        AutomationProperties.SetAutomationId(pageNumber, "Preview.PageNumber"); AutomationProperties.SetName(pageNumber, "Номер страницы");
        pageNumber.PreviewKeyDown += async (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; await RunAsync(() => preview?.GoToPageAsync(pageNumber.Text) ?? Task.CompletedTask); } };
        pageGo = ActionButton("Перейти", "Preview.Go", () => preview?.GoToPageAsync(pageNumber.Text) ?? Task.CompletedTask);
        pageRotate = ActionButton("Повернуть", "Preview.Rotate", () => preview?.RotateAsync() ?? Task.CompletedTask);
        zoomOut = ActionButton("−", "Preview.ZoomOut", () => preview?.ZoomAsync(-1) ?? Task.CompletedTask);
        zoomIn = ActionButton("+", "Preview.ZoomIn", () => preview?.ZoomAsync(1) ?? Task.CompletedTask);
        foreach (var control in new FrameworkElement[] { pageFirst, pagePrevious, pageNumber, pageGo, pageNext, pageLast, pageRotate, zoomOut, zoomIn }) toolbar.Children.Add(control);
        DockPanel.SetDock(toolbar, Dock.Top); pane.Children.Add(toolbar);
        pageStatus = new TextBlock { Padding = new Thickness(5), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(pageStatus, "Preview.Status"); DockPanel.SetDock(pageStatus, Dock.Bottom); pane.Children.Add(pageStatus);
        pageImage = new Image { Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top };
        AutomationProperties.SetAutomationId(pageImage, "Preview.Page");
        imageScroll = new ScrollViewer { Content = pageImage, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
        imageScroll.SizeChanged += (_, _) => UpdatePreviewWidth(); pane.Children.Add(imageScroll); return pane;
    }

    private void UpdatePreview()
    {
        if (pageStatus is null) return;
        var preview = model.Preview; var frame = preview?.Frame;
        pageStatus.Text = preview?.Status ?? "Синтетический режим списка не содержит файлов изображений.";
        bool ready = !closing && preview is { IsBusy: false, Frame: not null };
        pagePrevious!.IsEnabled = ready && preview!.PageIndex > 0;
        pageNext!.IsEnabled = ready && preview!.PageIndex + 1 < frame!.PageCount;
        pageFirst!.IsEnabled = pagePrevious.IsEnabled; pageLast!.IsEnabled = pageNext.IsEnabled;
        pageGo!.IsEnabled = ready; pageNumber!.IsEnabled = ready;
        pageRotate!.IsEnabled = ready; zoomIn!.IsEnabled = ready && preview!.Resolution < 3200; zoomOut!.IsEnabled = ready && preview!.Resolution > 800;
        if (!ReferenceEquals(displayedFrame, frame))
        {
            displayedFrame = frame;
            if (frame is null) pageImage!.Source = null;
            else
            {
                // WPF owns its copy; a frozen source is detached from decoder/IPC buffer lifetime.
                pageNumber.Text = (preview!.PageIndex + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
                var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
                bitmap.Freeze(); pageImage!.Source = bitmap; imageScroll!.ScrollToTop();
            }
        }
        UpdatePreviewWidth();
    }
    private void UpdatePreviewWidth()
    {
        if (pageImage is not null && imageScroll is not null && model.Preview is { Frame: { } frame } preview)
            pageImage.Width = Math.Min(frame.Width, Math.Max(100, imageScroll.ActualWidth - 24)) * preview.Resolution / 1600d;
    }

    private bool CanRenameFolder() => !closing && workspace.IsWork && catalogDialog is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanRename;

    /// <summary>Captures a folder before showing one owned nonmodal editor; a successful write only changes its tree label.</summary>
    private Task OpenRenameAsync()
    {
        if (!CanRenameFolder()) return Task.CompletedTask;
        var edit = folderController.BeginRename();
        folderEditor = new FolderNameWindow(edit) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderController.CompleteAsync(edit));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
        return Task.CompletedTask;
    }

    private bool CanCreateFolder() => !closing && workspace.IsWork && catalogDialog is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanCreate;

    /// <summary>Maps native ordinary/Ctrl drag gestures to the same captured controller used by the destination dialog.</summary>
    /// <remarks>DragDrop only tracks the user's gesture; database work starts asynchronously after it returns. Foreign/process data is rejected.</remarks>
    private void WireFolderDragging(TreeView tree)
    {
        Point? origin = null; FolderNode? source = null;
        FolderMoveController? drag = null; WorkFolderKey? destination = null; FolderMoveKind kind = default;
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
            if (!workspace.IsWork || catalogDialog is not null || workWindow is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanMove || source?.Key != model.SelectedFolder?.Key) return;
            await RunAsync(async () =>
            {
                var operation = folderController.BeginMove(); drag = operation; destination = null; UpdateState();
                try
                {
                    DragDrop.DoDragDrop(tree, new DataObject(typeof(FolderMoveController), operation), DragDropEffects.Move);
                    if (!closing && destination is { } target) await operation.ConfirmAsync(target, kind);
                }
                finally
                {
                    drag = null;
                    await folderController.CompleteAsync(operation);
                    if (!closing && operation.Error.Length > 0) model.ShowFolderOperationError(operation.Error);
                    UpdateState();
                }
            });
        };
        void DragTarget(DragEventArgs e, bool drop)
        {
            var target = NodeAt(e.OriginalSource);
            var mode = e.KeyStates.HasFlag(DragDropKeyStates.ControlKey) ? FolderMoveKind.Before : FolderMoveKind.Into;
            bool allowed = !closing && drag is not null && e.Data.GetDataPresent(typeof(FolderMoveController)) &&
                ReferenceEquals(e.Data.GetData(typeof(FolderMoveController)), drag) && target is not null && drag.CanMoveTo(target.Key, mode);
            e.Effects = allowed ? DragDropEffects.Move : DragDropEffects.None; e.Handled = true;
            if (drop && allowed) { destination = target!.Key; kind = mode; }
        }
        tree.DragOver += (_, e) => DragTarget(e, false); tree.Drop += (_, e) => DragTarget(e, true);
    }

    /// <summary>Finds the nearest nested item, rather than the employee-root container owned directly by TreeView.</summary>
    private static TreeViewItem? FolderItemFromElement(DependencyObject element)
    {
        for (DependencyObject? current = element; current is not null;
            current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current))
            if (current is TreeViewItem item) return item;
        return null;
    }

    /// <summary>Opens the captured source's accessible destination view; the controller owns writes and reconciliation.</summary>
    private Task OpenMoveAsync()
    {
        if (closing || !workspace.IsWork || catalogDialog is not null || workWindow is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanMove) return Task.CompletedTask;
        var operation = folderController.BeginMove();
        folderEditor = new FolderMoveWindow(operation) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderController.CompleteAsync(operation));
            UpdateState();
        };
        folderEditor.Show(); UpdateState(); return Task.CompletedTask;
    }

    /// <summary>Shows the captured target's passive confirmation; the controller owns deletion and reconciliation.</summary>
    private Task OpenDeleteAsync()
    {
        if (closing || !workspace.IsWork || workWindow is not null || catalogDialog is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanDelete) return Task.CompletedTask;
        var operation = folderController.BeginDelete();
        folderEditor = new FolderDeleteWindow(operation) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderController.CompleteAsync(operation));
            UpdateState();
        };
        folderEditor.Show(); UpdateState(); return Task.CompletedTask;
    }

    /// <summary>Captures the destination once; confirmed creation selects its new child even if navigation moved during the write.</summary>
    private Task OpenCreateAsync()
    {
        if (!CanCreateFolder()) return Task.CompletedTask;
        var edit = folderController.BeginCreate();
        folderEditor = new FolderNameWindow(edit, create: true) { Owner = this };
        folderEditor.Closed += async (_, _) =>
        {
            folderEditor = null;
            if (!closing) await RunAsync(() => folderController.CompleteAsync(edit));
            UpdateState();
        };
        folderEditor.Show(); UpdateState();
        return Task.CompletedTask;
    }

    private int? OwnEmployeeId => model.Folders.FirstOrDefault(x => x.CanCreate && x.IsRoot)?.Key.EmployeeId;
    private bool CanOpenMailingLists=>!closing && !searchActionBusy && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && mailingFactory is not null;
    private bool CanOpenSearch=>!closing && !searchActionBusy && !model.IsBusy && workWindow is null && catalogDialog is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && searchWorkflow is not null && OwnEmployeeId.HasValue;
    private bool CanOpenSend=>CanOpenMailingLists && sendFactory is not null && model.SelectedFolder?.CanManageWork==true && CapturedDocumentIds().Length is >0 and <=100;
    /// <summary>Forwards captured selection to the shared controller and owns the asynchronous composer window lifetime.</summary>
    private async Task OpenSendAsync()
    {
        if(!CanOpenSend)return;
        var source=model.SelectedFolder!.Key;
        var context=await interactions.PrepareCapturedSendAsync(source,CapturedDocuments());
        if(closing || workWindow is not null || !workspace.IsWork || model.SelectedFolder?.Key!=context.Source)return;
        var operation=sendFactory!(context.Source,context.Documents.ToArray());workController=operation;workWindow=new MessageSendWindow(operation,mailingFactory!){Owner=this};
        workWindow.Closed+=async(_,_)=>
        {await operation.DisposeAsync();workWindow=null;workController=null;
            if(!closing)await RunAsync(async()=>
            {
                await interactions.CompleteSendAsync(context,operation);workspace.ReconcileSelection();
                if(workspace.IsWork&&model.SelectedFolder?.Key==context.Source&&context.Documents.Count==1)workspace.AdoptCurrentDocument();
            });UpdateState();};
        workWindow.Show();UpdateState();
    }
    /// <summary>Owns the independent list manager and its queued controller for this window lifetime.</summary>
    private Task OpenMailingListsAsync()
    {
        if(!CanOpenMailingLists)return Task.CompletedTask;
        var operation=mailingFactory!();workController=operation;workWindow=new MailingListWindow(operation){Owner=this};
        workWindow.Closed+=async(_,_)=>{await operation.DisposeAsync();workWindow=null;workController=null;UpdateState();};
        workWindow.Show();UpdateState();return Task.CompletedTask;
    }
    /// <summary>Captures current source selection across pages; stale UI containers cannot redirect a batch after navigation.</summary>
    private int[] CapturedDocumentIds()=>CapturedDocuments().Select(x=>x.DocumentId).Distinct().ToArray();
    private bool CanOpenDocumentWork => !closing && !searchActionBusy && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && documentWorkFactory is not null && OwnEmployeeId.HasValue;
    private WorkDocument[] CapturedDocuments()=>workspace.CaptureWorkSelection();
    private bool CanMarkMessages=>!closing && !model.IsBusy && model.ReadMarks is {IsBusy:false,RequiresRefresh:false} &&
        workWindow is null && folderController.ActiveEditor is null && history?.IsBusy!=true && CapturedDocuments().Length>0;
    /// <summary>Captures the current selection for the controller; Space only reads, the toolbar toggles based on any unread row.</summary>
    private Task MarkMessagesAsync(bool readOnly)=>CanMarkMessages ? model.ReadMarks!.MarkAsync(CapturedDocuments(),readOnly) : Task.CompletedTask;

    /// <summary>Opens the queued batch controller with immutable document identities and reconciles the owner after any attempted write.</summary>
    private Task OpenWorkBatchAsync(bool ending)
    {
        var ids=CapturedDocumentIds();
        if(!CanOpenDocumentWork || workBatchFactory is null || ids.Length==0 || model.SelectedFolder?.CanManageWork!=true)return Task.CompletedTask;
        var operation=workBatchFactory(model.SelectedFolder!.Key,ids,ending);workController=operation;
        workWindow=new WorkBatchWindow(operation){Owner=this};
        workWindow.Closed+=async(_,_)=>
        {
            await operation.DisposeAsync();workWindow=null;workController=null;
            if(!closing && operation.RequiresOwnerRefresh)await RunAsync(workspace.RefreshAsync);
            UpdateState();
        };
        workWindow.Show();UpdateState();return Task.CompletedTask;
    }

    /// <summary>Captures a code or opens an empty lookup; the controller owns document actions and owner reconciliation.</summary>
    private Task OpenDocumentWorkAsync(int? documentId)
    {
        if (!CanOpenDocumentWork) return Task.CompletedTask;
        var operation = documentWorkFactory!(workspace.IsWork&&model.SelectedFolder?.CanManageWork == true ? model.SelectedFolder.Key.EmployeeId : OwnEmployeeId!.Value); workController = operation;
        workWindow = new DocumentWorkWindow(operation, documentId) { Owner = this };
        workWindow.Closed += async (_, _) =>
        {
            await operation.DisposeAsync(); workWindow = null; workController = null;
            if (!closing && operation.RequiresOwnerRefresh) await RunAsync(workspace.RefreshAsync);
            UpdateState();
        };
        workWindow.Show(); UpdateState(); return Task.CompletedTask;
    }

    /// <summary>Observes framework event tasks; expected archive errors are already represented by the model.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        if (closing) return;
        try { await action(); }
        catch (Exception error) { logger.LogError("Presentation action failed: {ExceptionType}", error.GetType().Name); model.ShowInteractionFailure(); }
    }

    private bool CanUseHistory=>!closing && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null;
    /// <summary>Replays captured legacy entries and refreshes the current navigation context even after an uncertain result.</summary>
    private async Task ReplayHistoryAsync(bool forward,int count=1)
    {
        if(!CanUseHistory || history is null || !(forward ? history.CanRedo : history.CanUndo))return;
        if(workspace.IsShared){await history.ReplayAsync(forward,count);if(!closing)await workspace.RefreshAsync();}
        else await interactions.ReplayHistoryAsync(history,forward,count,()=>!closing);
        workspace.ReconcileSelection();UpdateState();
    }
    /// <summary>Provides legacy multi-undo/redo selection through an accessible context menu; each item includes all newer entries.</summary>
    private void AttachHistoryMenu(Button button,bool forward)
    {
        button.ContextMenu=new ContextMenu();
        button.ContextMenuOpening+=(_,e)=>
        {
            if(!CanUseHistory || history is null){e.Handled=true;return;}
            button.ContextMenu.Items.Clear();var entries=forward ? history.Redo : history.Undo;
            for(int i=0;i<entries.Count;i++)
            {
                int count=i+1;var item=new MenuItem{Header=$"{count}. {entries[i].Caption}"};
                AutomationProperties.SetAutomationId(item,$"History.{(forward ? "Redo" : "Undo")}.{count}");
                item.Click+=async(_,_)=>await RunAsync(()=>ReplayHistoryAsync(forward,count));button.ContextMenu.Items.Add(item);
            }
        };
    }

    /// <summary>Cancels owned loads and drains diagnostics before permitting the final window close.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false;
        logger.LogDebug("Main window shutdown started");
        try
        {
            notifications.SetEnabled(false);
            if (subscriptions is not null) await subscriptions.DisposeAsync();
            if (notificationSource is not null)
            {
                // Receive fault is observed by the owned task; disposal still releases the socket.
                try { await notificationSource.DisposeAsync(); } catch (Exception error) { logger.LogWarning("Notification transport close: {ErrorType}", error.GetType().Name); }
                if (notificationReceiver is not null) await notificationReceiver;
            }
            await notifications.DisposeAsync();
            if(documentPeople is {} people){await people.DisposeAsync();documentPeople=null;}
            if(catalogDialog is CurrentOrganizationWindow organization)await organization.CloseOwnedAsync();
            else if(catalogDialog is LookupWindow picker)await picker.CloseOwnedAsync();
            else if(catalogDialog is CatalogShareWindow sharing)await sharing.CloseOwnedAsync();
            else if(catalogDialog is DocumentLinksWindow links)await links.CloseOwnedAsync();
            else catalogDialog?.Close();
            logger.LogDebug("Main window notification shutdown completed");
            if(workWindow is MessageSendWindow composer)await composer.CloseOwnedAsync();
            else if(workWindow is IOwnedLookupWindow ownedSearch)await ownedSearch.CloseOwnedAsync();
            else if (workController is { } work) { await work.DisposeAsync(); workWindow?.Close(); }
            logger.LogDebug("Main window child workflow shutdown completed");
            if(model.ReadMarks is {} reads){await reads.DisposeAsync();reads.PropertyChanged-=ModelChanged;}
            if (folderEditor is { } editor) { editor.IsEnabled = false; await folderController.DisposeAsync(); editor.Close(); }
            else await folderController.DisposeAsync();
            if(history is not null){await history.DisposeAsync();history.PropertyChanged-=ModelChanged;}
            if(columnsWindow is {} columns)await columns.CloseOwnedAsync();
            await display.DisposeAsync();
            await workspace.DisposeAsync();workspace.PropertyChanged-=ModelChanged;
            await model.DisposeAsync(); model.PropertyChanged -= ModelChanged;
            if (model.Messages is not null) model.Messages.PropertyChanged -= ModelChanged;
            messagePane?.Dispose();
            if (model.Preview is not null) model.Preview.PropertyChanged -= ModelChanged;
            if (previewResources is not null) await previewResources.DisposeAsync();
            await logs.DisposeAsync();
        }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }

    /// <summary>Owns the optional stand receive task; transport failure leaves periodic authoritative reads available.</summary>
    private async Task ReceiveNotificationsAsync()
    {
        try { await notificationSource!.RunAsync(hint => notifications.Publish(hint), default); }
        catch (Exception error) { logger.LogWarning("Notification transport failed ({ErrorType}); control reconciliation remains enabled", error.GetType().Name); }
    }
}
