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

/// <summary>Archive browser with navigation/work list on the left and read-only image/metadata tabs on the right.</summary>
/// <remarks>
/// Keeps tree/list beside the document surface, but full mandatory legacy composition
/// (menus/toolbars, InfoGrid placements and DocControl sections) remains pending;
/// docs/legacy-ui-composition.md records the source map and acceptance gaps. Owns the model until async close;
/// event-handler Tasks are awaited. Preview changes no files, stored rotations or read marks.
/// </remarks>
internal sealed class MainWindow : Window
{
    private readonly ArchiveViewModel model;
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
        Func<Action<DatabaseNotification>, NotificationSubscriptionSession>? subscriptionFactory = null, Func<FoundSearchController>? searchFactory = null)
    {
        this.model = model; this.logs = logs; this.logger = logger;
        interactions = new(model);
        this.previewResources = previewResources;
        this.documentWorkFactory = documentWorkFactory;
        this.searchFactory = searchFactory;
        this.workBatchFactory = workBatchFactory;
        this.history=history;
        this.mailingFactory=mailingFactory;
        this.sendFactory=sendFactory;
        this.notificationSource = notificationSource;
        notifications = new NotificationController(async (batch, token) =>
        {
            subscriptions?.RequestReconciliation();
            await (await Dispatcher.InvokeAsync(() => model.ReconcileExternalAsync(batch, token)));
        }, notificationLogger ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<NotificationQueue>.Instance);
        subscriptions = subscriptionFactory?.Invoke(hint => notifications.Publish(hint));
        folderController = new(model, folderRenamer, folderCreator, folderDeleter, folderMover);
        Title = demo ? "Архив документов — тестовые данные" : "Архив документов";
        Width = 1220; Height = 800; MinWidth = 850; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        DataContext = model;
        AutomationProperties.SetAutomationId(this, "DocView.MainWindow");
        var layout = new DockPanel();
        var toolbar = new ToolBar { Padding = new Thickness(6) };
        refresh = ActionButton("Обновить (F5)", "Archive.Refresh", model.RefreshAsync);
        cancel = ActionButton("Отмена (Esc)", "Archive.Cancel", () => { model.Cancel(); return Task.CompletedTask; });
        toolbar.Items.Add(refresh); toolbar.Items.Add(cancel); toolbar.Items.Add(new Separator());
        if (simulateNotification is not null)
            toolbar.Items.Add(ActionButton("Тест: внешнее изменение", "Notifications.Simulate", simulateNotification));
        renameFolder = ActionButton("Переименовать папку", "Archive.RenameFolder", OpenRenameAsync);
        createFolder = ActionButton("Создать папку", "Archive.CreateFolder", OpenCreateAsync);
        toolbar.Items.Add(createFolder);
        toolbar.Items.Add(renameFolder);
        deleteFolder = ActionButton("Удалить папку", "Archive.DeleteFolder", OpenDeleteAsync);
        toolbar.Items.Add(deleteFolder);
        moveFolder = ActionButton("Переместить папку…", "Archive.MoveFolder", OpenMoveAsync);
        toolbar.Items.Add(moveFolder);
        toolbar.Items.Add(new TextBlock { Text = demo ? "Тестовый архив · синтетические данные" : "Рабочий архив", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(toolbar, Dock.Top); layout.Children.Add(toolbar);
        var documentTools = new ToolBar { Padding = new Thickness(6) };
        findDocument = ActionButton("Документ по коду…", "Archive.FindDocument", () => OpenDocumentWorkAsync(null));
        workPlaces = ActionButton("Расположения документа…", "Archive.WorkPlaces", () => OpenDocumentWorkAsync(model.SelectedDocument?.DocumentId));
        documentTools.Items.Add(findDocument); documentTools.Items.Add(workPlaces);
        searchDocuments = ActionButton("Поиск по кодам / Найденные…", "Archive.SearchFound", OpenSearchAsync);
        documentTools.Items.Add(searchDocuments);
        editWork=ActionButton("Изменить расположения…","Archive.EditWork",()=>OpenWorkBatchAsync(false));
        endWork=ActionButton("Завершить работу…","Archive.EndWork",()=>OpenWorkBatchAsync(true));
        documentTools.Items.Add(editWork);documentTools.Items.Add(endWork);
        undoWork=ActionButton("Отменить","Archive.UndoWork",()=>ReplayHistoryAsync(false));
        redoWork=ActionButton("Повторить","Archive.RedoWork",()=>ReplayHistoryAsync(true));
        clearHistory=ActionButton("Очистить историю","Archive.ClearHistory",()=>{history?.Clear();return Task.CompletedTask;});
        documentTools.Items.Add(undoWork);documentTools.Items.Add(redoWork);documentTools.Items.Add(clearHistory);
        if (model.Messages is { } messages)
            documentTools.Items.Add(ActionButton("Сообщения", "Archive.ToggleMessages", () => messages.SetVisibleAsync(!messages.IsVisible)));
        AttachHistoryMenu(undoWork,false);AttachHistoryMenu(redoWork,true);
        DockPanel.SetDock(documentTools, Dock.Top); layout.Children.Add(documentTools);
        if(model.ReadMarks is {} readMarks)
        {
            var messageTools=new ToolBar {Padding=new Thickness(6)};
            if(sendFactory is not null){sendMessage=ActionButton("Отправить сообщение (F7)…","Archive.SendMessage",OpenSendAsync);messageTools.Items.Add(sendMessage);}
            if(mailingFactory is not null){mailingLists=ActionButton("Списки рассылки…","Archive.MailingLists",OpenMailingListsAsync);messageTools.Items.Add(mailingLists);}
            markRead=ActionButton("Отметить прочитанным","Archive.MarkRead",()=>MarkMessagesAsync(false));
            messageTools.Items.Add(markRead);readStatus=new TextBlock {Margin=new Thickness(8,0,0,0),VerticalAlignment=VerticalAlignment.Center};
            AutomationProperties.SetAutomationId(readStatus,"Archive.ReadStatus");messageTools.Items.Add(readStatus);
            DockPanel.SetDock(messageTools,Dock.Top);layout.Children.Add(messageTools);
            readMarks.PropertyChanged+=ModelChanged;
        }
        historyStatus=new TextBlock{Margin=new Thickness(8,2,8,2),TextWrapping=TextWrapping.Wrap};
        AutomationProperties.SetAutomationId(historyStatus,"Archive.HistoryStatus");DockPanel.SetDock(historyStatus,Dock.Bottom);layout.Children.Add(historyStatus);
        var status = BoundText(nameof(model.Status), "Archive.Status");
        status.Padding = new Thickness(8); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var error = BoundText(nameof(model.Error), "Archive.Error");
        error.Foreground = Brushes.DarkRed; error.Padding = new Thickness(8, 2, 8, 2); error.TextWrapping = TextWrapping.Wrap;
        DockPanel.SetDock(error, Dock.Top); layout.Children.Add(error);

        // Legacy places the tree above the work list, beside the document surface.
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(460), MinWidth = 330 });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        var left = new Grid();
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(220), MinHeight = 100 });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var tree = new TreeView { Margin = new Thickness(6), BorderBrush = Brushes.LightGray };
        AutomationProperties.SetAutomationId(tree, "Archive.Folders");
        tree.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Folders)));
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
        tree.SelectedItemChanged += async (_, e) => { if (!model.IsReconcilingSelection && e.NewValue is FolderNode folder && !ReferenceEquals(folder, model.SelectedFolder)) await RunAsync(() => model.SelectFolderAsync(folder)); };
        tree.AddHandler(TreeViewItem.SelectedEvent, new RoutedEventHandler((_, e) => { if (e.OriginalSource is TreeViewItem item) item.BringIntoView(); }));
        tree.ContextMenuOpening += (_, e) =>
        {
            if (tree.SelectedItem is not FolderNode folder || !folder.CanCreate) { e.Handled = true; return; }
            ((MenuItem)tree.ContextMenu.Items[0]).IsEnabled = CanCreateFolder();
            ((MenuItem)tree.ContextMenu.Items[1]).IsEnabled = CanRenameFolder();
            ((MenuItem)tree.ContextMenu.Items[2]).IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && folderController.CanDelete;
            ((MenuItem)tree.ContextMenu.Items[3]).IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && folderController.CanMove;
        };
        tree.PreviewMouseRightButtonDown += (_, e) =>
        {
            if (e.OriginalSource is DependencyObject source)
            {
                var item = FolderItemFromElement(source);
                if (item is not null) item.IsSelected = true;
            }
        };
        var renameItem = new MenuItem { Header = "Переименовать…" };
        renameItem.Click += async (_, _) => await RunAsync(OpenRenameAsync);
        var createItem = new MenuItem { Header = "Создать папку…" };
        createItem.Click += async (_, _) => await RunAsync(OpenCreateAsync);
        tree.ContextMenu = new ContextMenu(); tree.ContextMenu.Items.Add(createItem); tree.ContextMenu.Items.Add(renameItem);
        var deleteItem = new MenuItem { Header = "Удалить папку…" };
        deleteItem.Click += async (_, _) => await RunAsync(OpenDeleteAsync);
        tree.ContextMenu.Items.Add(deleteItem);
        var moveItem = new MenuItem { Header = "Переместить…" };
        moveItem.Click += async (_, _) => await RunAsync(OpenMoveAsync); tree.ContextMenu.Items.Add(moveItem);
        WireFolderDragging(tree);
        left.Children.Add(tree);
        var horizontal = new GridSplitter { Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Gainsboro };
        Grid.SetRow(horizontal, 1); left.Children.Add(horizontal);
        var list = new DockPanel { Margin = new Thickness(6) };
        var listTitle = new TextBlock { Text = "Документы в папке", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6) };
        DockPanel.SetDock(listTitle, Dock.Top); list.Children.Add(listTitle);
        var pager = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        previous = ActionButton("Назад", "Archive.PreviousPage", () => model.ChangePageAsync(-1));
        next = ActionButton("Далее", "Archive.NextPage", () => model.ChangePageAsync(1));
        pager.Children.Add(previous); pager.Children.Add(next);
        DockPanel.SetDock(pager, Dock.Bottom); list.Children.Add(pager);
        documents = CreateDocumentGrid();
        documents.SelectionChanged += async (_, _) =>
        {
            if(model.IsReconcilingSelection)return;
            var selected=documents.SelectedItems.Cast<WorkDocument>().ToArray();
            await RunAsync(() => model.SelectDocumentsAsync(selected));
            UpdateState();
        };
        documents.PreviewKeyDown+=async(_,e)=>
        {
            if(e.Key==Key.Space && Keyboard.Modifiers==ModifierKeys.None)
            {e.Handled=true;await RunAsync(()=>MarkMessagesAsync(true));}
        };
        list.Children.Add(documents); Grid.SetRow(list, 2); left.Children.Add(list);
        split.Children.Add(left);
        var vertical = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Gainsboro };
        Grid.SetColumn(vertical, 1); split.Children.Add(vertical);
        var right = new DockPanel { Margin = new Thickness(12) };
        var heading = new TextBlock { Text = "Карточка документа", FontSize = 22, Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(heading, Dock.Top); right.Children.Add(heading);
        var scope = new TextBlock { Text = "Реквизиты и описание документа", Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) };
        DockPanel.SetDock(scope, Dock.Top); right.Children.Add(scope);
        card = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 26 };
        AutomationProperties.SetAutomationId(card, "Archive.DocumentCard");
        right.Children.Add(new ScrollViewer { Content = card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var tabs = new TabControl();
        var imageTab = new TabItem { Header = "Изображение", Content = CreatePreviewPane() };
        var metadataTab = new TabItem { Header = "Реквизиты", Content = right };
        AutomationProperties.SetAutomationId(imageTab, "Archive.ImageTab"); AutomationProperties.SetAutomationId(metadataTab, "Archive.MetadataTab");
        tabs.Items.Add(imageTab); tabs.Items.Add(metadataTab); tabs.SelectedIndex = model.Preview is null ? 1 : 0;
        var documentPane = new DockPanel();
        if (model.Messages is { } messageController)
        {
            messagePane = new MessagePane(messageController, RunAsync);
            DockPanel.SetDock(messagePane, Dock.Bottom); documentPane.Children.Add(messagePane);
            messageController.PropertyChanged += ModelChanged;
        }
        documentPane.Children.Add(tabs);
        Grid.SetColumn(documentPane, 2); split.Children.Add(documentPane); layout.Children.Add(split); Content = layout;
        model.PropertyChanged += ModelChanged;
        if(history is not null)history.PropertyChanged+=ModelChanged;
        if (model.Preview is not null) model.Preview.PropertyChanged += ModelChanged;
        Loaded += async (_, _) => await RunAsync(async()=>
        {
            if(model.ReadMarks is {} reads)await reads.InitializeAsync();await model.RefreshAsync();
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
            if (e.Key == Key.F5) { e.Handled = true; if (folderController.ActiveEditor is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true) await RunAsync(model.RefreshAsync); }
            if (e.Key == Key.Escape) { e.Handled = true; model.Cancel(); }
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
            CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Extended,
            SelectionUnit = DataGridSelectionUnit.FullRow, EnableRowVirtualization = true, EnableColumnVirtualization = true,
            HeadersVisibility = DataGridHeadersVisibility.Column, RowHeaderWidth = 0, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal };
        AutomationProperties.SetAutomationId(grid, "Archive.Documents");
        // Keep the bounded data page separate from its viewport: recycled containers
        // are created on demand, with no offscreen row cache or outer ScrollViewer.
        ScrollViewer.SetCanContentScroll(grid, true);
        VirtualizingPanel.SetIsVirtualizing(grid, true);
        VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(grid, new VirtualizationCacheLength(0));
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Documents)));
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Прочитан", Binding = new Binding(nameof(WorkDocument.IsRead)) { Mode = BindingMode.OneWay }, Width = 65 });
        void Column(string header, string property, int width, string? format = null) => grid.Columns.Add(new DataGridTextColumn
        { Header = header, Binding = new Binding(property) { StringFormat = format }, Width = width });
        Column("Название", nameof(WorkDocument.Title), 210); Column("Тип", nameof(WorkDocument.TypeName), 110);
        Column("Номер", nameof(WorkDocument.Number), 90); Column("Дата", nameof(WorkDocument.DocumentDate), 95, "dd.MM.yyyy");
        Column("Сообщение", nameof(WorkDocument.MessageAt), 135, "dd.MM.yyyy HH:mm");
        Column("Проведено", nameof(WorkDocument.AccountingMarks), 70); Column("Описание", nameof(WorkDocument.Description), 220);
        Column("Код", nameof(WorkDocument.DocumentId), 80);
        var rows = new Style(typeof(DataGridRow));
        rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(WorkDocument.WorkItemId)) { StringFormat = "Document.{0}" }));
        var unread = new DataTrigger { Binding = new Binding(nameof(WorkDocument.IsRead)), Value = false };
        unread.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); rows.Triggers.Add(unread); grid.RowStyle = rows;
        return grid;
    }

    private Button ActionButton(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 5, 0) };
        AutomationProperties.SetAutomationId(button, id);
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
        if (ReferenceEquals(sender, model) && e.PropertyName == nameof(model.Details))
            subscriptions?.SelectDocument(model.Details?.DocumentId);
        if(ReferenceEquals(sender,model) && e.PropertyName==nameof(model.Documents) && model.IsReconcilingSelection)
        {
            documents.SelectedItems.Clear();var ids=model.SelectedWorkItemIds.ToHashSet();
            foreach(var row in model.Documents.Where(d=>ids.Contains(d.WorkItemId)))documents.SelectedItems.Add(row);
        }
        UpdateState();
    }
    private void UpdateState()
    {
        notifications.SetEnabled(archiveLoaded && IsActive && WindowState != WindowState.Minimized && !closing
            && !model.IsBusy && !model.IsCardBusy && folderController.ActiveEditor is null
            && workWindow is null && history?.IsBusy != true && model.ReadMarks?.IsBusy != true);
        model.ReadMarks?.SetSuspended(closing || folderController.ActiveEditor is not null || workWindow is not null || history?.IsBusy==true);
        refresh.IsEnabled = !closing && !model.IsBusy && folderController.ActiveEditor is null && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true;
        if(markRead is not null)
        {
            markRead.IsEnabled=CanMarkMessages;
            markRead.Content=CapturedDocuments().Any(d=>!d.IsRead) ? "Отметить прочитанным" : "Отметить непрочитанным";
            readStatus!.Text=model.ReadMarks!.Status;
        }
        renameFolder.IsEnabled = CanRenameFolder();
        if(mailingLists is not null)mailingLists.IsEnabled=CanOpenMailingLists;
        if(sendMessage is not null)sendMessage.IsEnabled=CanOpenSend;
        createFolder.IsEnabled = CanCreateFolder();
        deleteFolder.IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanDelete;
        moveFolder.IsEnabled = !closing && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanMove;
        findDocument.IsEnabled = CanOpenDocumentWork;
        searchDocuments.IsEnabled = CanOpenSearch;
        workPlaces.IsEnabled = CanOpenDocumentWork && model.SelectedDocument is not null && model.SelectedFolder?.CanManageWork == true;
        editWork.IsEnabled=endWork.IsEnabled=CanOpenDocumentWork && workBatchFactory is not null && model.SelectedFolder?.CanManageWork==true && CapturedDocumentIds().Length>0;
        undoWork.IsEnabled=CanUseHistory && history?.CanUndo==true;redoWork.IsEnabled=CanUseHistory && history?.CanRedo==true;
        clearHistory.IsEnabled=CanUseHistory && history is not null && (history.Undo.Count+history.Redo.Count>0 || history.IsUncertain);
        undoWork.ToolTip=history?.Undo.FirstOrDefault()?.Caption;redoWork.ToolTip=history?.Redo.FirstOrDefault()?.Caption;
        historyStatus.Text=history?.IsBusy==true ? "Выполняется действие истории…" : history?.Status ?? "";
        cancel.IsEnabled = !closing && (model.IsBusy || model.IsCardBusy || model.Preview?.IsBusy == true || model.Messages?.IsBusy == true || model.ReadMarks?.IsBusy==true);
        previous.IsEnabled = !closing && !model.IsBusy && model.Offset > 0;
        next.IsEnabled = !closing && !model.IsBusy && model.HasMore;
        if (model.IsCardBusy) card.Text = "Загрузка реквизитов…";
        else if (model.Details is { } d)
            card.Text = $"{d.Title}\n\nТип: {d.TypeName}\nНомер: {d.Number}\nДата: {d.DocumentDate:dd.MM.yyyy}\nКод документа: {d.DocumentId}\n\n{d.Description}\n\nПризнак защиты: {d.Protection}\nСохранено: {d.SavedAt:dd.MM.yyyy HH:mm}\nИзменено: {d.ModifiedAt:dd.MM.yyyy HH:mm}\n\n" +
                (d.MainImageId is { } image ? $"Основное изображение: {image}. См. вкладку «Изображение»." : "Основное изображение не назначено.");
        else card.Text = "Выберите документ в списке слева.";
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

    private bool CanRenameFolder() => !closing && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanRename;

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

    private bool CanCreateFolder() => !closing && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.CanCreate;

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
            if (workWindow is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanMove || source?.Key != model.SelectedFolder?.Key) return;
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
        if (closing || workWindow is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanMove) return Task.CompletedTask;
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
        if (closing || workWindow is not null || history?.IsBusy==true || model.ReadMarks?.IsBusy==true || !folderController.CanDelete) return Task.CompletedTask;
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
    private bool CanOpenMailingLists=>!closing && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && mailingFactory is not null;
    private bool CanOpenSearch=>!closing && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && searchFactory is not null;
    /// <summary>Owns the search View lifetime; all search/set/paging behavior belongs to the shared controller.</summary>
    private Task OpenSearchAsync()
    {
        if (!CanOpenSearch) return Task.CompletedTask;
        var operation = searchFactory!(); int? employeeId = OwnEmployeeId; operation.SetEditorOperator(employeeId); workController = operation;
        var search = new FoundSearchWindow(operation, documentWorkFactory is not null && employeeId.HasValue
            ? () => documentWorkFactory(employeeId.Value) : null) { Owner = this }; workWindow = search;
        workWindow.Closed += async (_, _) =>
        {
            await operation.DisposeAsync(); workWindow = null; workController = null;
            if (!closing && search.RequiresOwnerRefresh) await RunAsync(model.RefreshAsync);
            UpdateState();
        };
        workWindow.Show(); UpdateState(); return Task.CompletedTask;
    }
    private bool CanOpenSend=>CanOpenMailingLists && sendFactory is not null && model.SelectedFolder?.CanManageWork==true && CapturedDocumentIds().Length is >0 and <=100;
    /// <summary>Forwards captured selection to the shared controller and owns the asynchronous composer window lifetime.</summary>
    private async Task OpenSendAsync()
    {
        if(!CanOpenSend)return;
        var context=await interactions.PrepareSendAsync(CapturedDocuments());
        if(closing || workWindow is not null)return;
        var operation=sendFactory!(context.Source,context.Documents.ToArray());workController=operation;workWindow=new MessageSendWindow(operation,mailingFactory!){Owner=this};
        workWindow.Closed+=async(_,_)=>
        {await operation.DisposeAsync();workWindow=null;workController=null;
            if(!closing)await RunAsync(()=>interactions.CompleteSendAsync(context,operation));UpdateState();};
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
    /// <summary>Captures only selected rows of the current page; stale UI containers cannot redirect a batch after navigation.</summary>
    private int[] CapturedDocumentIds()=>documents?.SelectedItems.Cast<WorkDocument>().Where(x=>model.Documents.Contains(x)).Select(x=>x.DocumentId).Distinct().ToArray() ?? [];
    private bool CanOpenDocumentWork => !closing && !model.IsBusy && workWindow is null && history?.IsBusy!=true && model.ReadMarks?.IsBusy!=true && folderController.ActiveEditor is null && documentWorkFactory is not null && OwnEmployeeId.HasValue;
    private WorkDocument[] CapturedDocuments()=>documents?.SelectedItems.Cast<WorkDocument>().Where(d=>model.Documents.Contains(d)).ToArray() ?? [];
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
            if(!closing && operation.RequiresOwnerRefresh)await RunAsync(model.RefreshAsync);
            UpdateState();
        };
        workWindow.Show();UpdateState();return Task.CompletedTask;
    }

    /// <summary>Captures a code or opens an empty lookup; the controller owns document actions and owner reconciliation.</summary>
    private Task OpenDocumentWorkAsync(int? documentId)
    {
        if (!CanOpenDocumentWork) return Task.CompletedTask;
        var operation = documentWorkFactory!(model.SelectedFolder?.CanManageWork == true ? model.SelectedFolder.Key.EmployeeId : OwnEmployeeId!.Value); workController = operation;
        workWindow = new DocumentWorkWindow(operation, documentId) { Owner = this };
        workWindow.Closed += async (_, _) =>
        {
            await operation.DisposeAsync(); workWindow = null; workController = null;
            if (!closing && operation.RequiresOwnerRefresh) await RunAsync(model.RefreshAsync);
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
        await interactions.ReplayHistoryAsync(history,forward,count,()=>!closing);UpdateState();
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
            logger.LogDebug("Main window notification shutdown completed");
            if(workWindow is MessageSendWindow composer)await composer.CloseOwnedAsync();
            else if(workWindow is FoundSearchWindow search)await search.CloseOwnedAsync();
            else if (workController is { } work) { await work.DisposeAsync(); workWindow?.Close(); }
            logger.LogDebug("Main window child workflow shutdown completed");
            if(model.ReadMarks is {} reads){await reads.DisposeAsync();reads.PropertyChanged-=ModelChanged;}
            if (folderEditor is { } editor) { editor.IsEnabled = false; await folderController.DisposeAsync(); editor.Close(); }
            else await folderController.DisposeAsync();
            if(history is not null){await history.DisposeAsync();history.PropertyChanged-=ModelChanged;}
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
