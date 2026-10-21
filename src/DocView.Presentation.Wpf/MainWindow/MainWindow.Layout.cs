using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private Grid? legacyBody, legacyLeft, legacyRight;
    private TextBlock? activeStatus;
    private bool restoringGridSelection;
    private IReadOnlyList<ArchiveDocumentRow>? lastGridPage;
    private int messagePlacement;
    private bool? lastMessageVisibility;
    private Button? groupingButton, filterButton;
    private Button? linksButton;
    private Window? catalogDialog;
    private Func<Task>? simulateNotificationAction;
    private MenuItem createItem = null!, renameItem = null!, deleteItem = null!, moveItem = null!;

    /// <summary>Constructs the source-derived main frame: menu/toolbar, shared tree/messages/list, document, status bar.</summary>
    /// <remarks>DIV-052 replaces source 309/8/right with user-requested 25/75 proportional widths and a movable splitter.
    /// Tree and message dimensions retain the existing persisted layout contract. Both command groups share one row and use toolbar overflow at narrow widths.
    /// Embedded document controls remain separately owned; source comparison alone does not establish runtime visual acceptance.</remarks>
    private FrameworkElement CreateLegacyLayout(TreeView tree, FrameworkElement list, FrameworkElement viewer)
    {
        var root = new DockPanel { Background = InterfaceBrushes.Control };
        var menu = CreateLegacyMenu(); DockPanel.SetDock(menu, Dock.Top); root.Children.Add(menu);
        var tools = new ToolBar { Background = InterfaceBrushes.Control, Padding = new Thickness(0), BorderThickness = new Thickness(0) };
        void Add(Button button, string tip)
        {
            string id = AutomationProperties.GetAutomationId(button); button.Content = CommandIcons.Content(id, id == "Catalog.Goto" ? "Архив" : AutomationProperties.GetName(button), true);
            button.ToolTip = tip; button.Padding = new Thickness(4, 1, 4, 1); button.Margin = new Thickness(0); button.MinWidth = 25; button.MinHeight = 23;
            button.BorderThickness = new Thickness(0); button.Background = Brushes.Transparent; tools.Items.Add(button);
        }
        void Separate()
        {
            var separator = new Border { Width = 7, Height = 22, BorderBrush = InterfaceBrushes.ControlDark, BorderThickness = new Thickness(1, 0, 0, 0), Margin = new Thickness(3, 1, 0, 1) };
            tools.Items.Add(separator);
        }
        AutomationProperties.SetAutomationId(tools, "Archive.MainToolbar");
        Button Borrow(string menuId, string iconId, string caption)
        {
            var item = menu.Items.OfType<MenuItem>().SelectMany(group => group.Items.OfType<MenuItem>())
                .Single(entry => AutomationProperties.GetAutomationId(entry) == menuId);
            var button = new Button { Command = item.Command, IsEnabled = item.Command is not null };
            AutomationProperties.SetAutomationId(button, iconId); AutomationProperties.SetName(button, caption);
            Add(button, caption); return button;
        }
        Add(searchDocuments, "Найти документ в архиве (F3)");
        Borrow("Menu.NewWindow", "Toolbar.NewWindow", "Открыть в новом окне (Ctrl+W)"); Separate();
        // scanButton/openFolder/navigation/profile controls were explicitly hidden in the legacy resource.
        Borrow("Menu.Properties", "Toolbar.Properties", "Свойства документа");
        Borrow("Menu.Save", "Menu.Save", "Сохранить документ в архив (F2)");
        foreach (var (commandId, iconId, caption) in new[] {
            ("Editor.Menu.SavePart", "Toolbar.SavePart", "Сохранить отдельные страницы (Ctrl+F2)"),
            ("Editor.Menu.SaveFragment", "Toolbar.SaveFragment", "Сохранить выделенный фрагмент в архив") })
        {
            var button = new Button { Command = new CurrentEditorToolbarCommand(
                () => (externalEditorSurface ?? contentSurface?.ActiveEditorSurface)?.CanExecuteMainToolbarAction(commandId) == true, () => {
                var surface = externalEditorSurface ?? contentSurface?.ActiveEditorSurface;
                return surface?.CaptureListMenuCommands60().GetValueOrDefault(commandId);
            }) };
            AutomationProperties.SetAutomationId(button, iconId); AutomationProperties.SetName(button, caption); Add(button, caption);
        }
        Separate(); Add(refresh, "Обновить список документов (F5)");
        groupingButton = ActionButton("Группировка…", "Catalog.Grouping", OpenCatalogGroupingAsync);
        filterButton = ActionButton("Фильтр…", "Catalog.Filter", OpenCatalogFilterAsync);
        Add(groupingButton, "Группировка документов (F4)"); Add(filterButton, "Фильтр (Ctrl+F)"); Separate();
        var webButton = new Button { Command = model.Preview?.ToggleWebCommand, IsEnabled = model.Preview is not null };
        AutomationProperties.SetAutomationId(webButton, "Preview.ShowWeb"); AutomationProperties.SetName(webButton, "Отображать электронную форму");
        Add(webButton, "Отображать электронную форму");
        if (model.Messages is { } messages) Add(ActionButton("Сообщения", "Archive.ToggleMessages", () => messages.SetVisibleAsync(!messages.IsVisible)), "Отображать сообщения");
        Separate(); Borrow("Menu.Print", "Menu.Print", "Печать изображения");
        if (sendMessage is not null) Add(sendMessage, "Отправить сообщение (F7)");
        var output = new Button(); AutomationProperties.SetAutomationId(output, "Menu.Email"); AutomationProperties.SetName(output, "Отправить документы из архива");
        var outputMenu = new ContextMenu();
        foreach (var (id, caption) in new[] { ("Menu.Email", "По электронной почте…"), ("Menu.ArchiveImageOutput", "Сохранить на диск…") })
        {
            var item = menu.Items.OfType<MenuItem>().SelectMany(group => group.Items.OfType<MenuItem>()).Single(entry => AutomationProperties.GetAutomationId(entry) == id);
            outputMenu.Items.Add(new MenuItem { Header = caption, Command = item.Command, IsEnabled = item.Command is not null });
        }
        output.ContextMenu = outputMenu; output.Click += (_, _) => { outputMenu.PlacementTarget = output; outputMenu.IsOpen = true; };
        Add(output, "Отправить документы из архива"); Separate();
        linksButton = ActionButton("Связи документа", "Archive.Links", OpenLinksAsync); Add(linksButton, "Связи документа");
        Separate(); Add(undoWork, "Отменить последнее действие"); Add(redoWork, "Повторить действие");
        // Independent overflow menus keep both command groups reachable without introducing
        // another row as selection, page-count text or the available width changes.
        var commandRow = new Grid { Background = InterfaceBrushes.Control, Margin = new Thickness(0, 5, 0, 0) };
        AutomationProperties.SetAutomationId(commandRow, "Archive.CommandRow");
        commandRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        commandRow.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        commandRow.Children.Add(tools);
        if (contentSurface?.HostCommandBand is { } viewerCommands)
        { Grid.SetColumn(viewerCommands, 1); commandRow.Children.Add(viewerCommands); }
        DockPanel.SetDock(commandRow, Dock.Top); root.Children.Add(commandRow);
        var bottom = new DockPanel { Height = 22, LastChildFill = true };
        cancel.Padding = new Thickness(3, 0, 3, 0); cancel.Margin = new Thickness(0); cancel.Content = "Отмена"; DockPanel.SetDock(cancel, Dock.Right); bottom.Children.Add(cancel);
        activeStatus = new TextBlock { Margin = new Thickness(3, 1, 3, 0), TextTrimming = TextTrimming.CharacterEllipsis };
        AutomationProperties.SetAutomationId(activeStatus, "Archive.Status"); bottom.Children.Add(activeStatus); DockPanel.SetDock(bottom, Dock.Bottom); root.Children.Add(bottom);
        var error = BoundText(nameof(workspace.Error), "Archive.Error"); error.Foreground = InterfaceBrushes.DarkRed; error.TextWrapping = TextWrapping.Wrap;
        var errorStyle = new Style(typeof(TextBlock)); var noError = new DataTrigger { Binding = new Binding(nameof(workspace.Error)), Value = "" };
        noError.Setters.Add(new Setter(VisibilityProperty, Visibility.Collapsed)); errorStyle.Triggers.Add(noError); error.Style = errorStyle;
        DockPanel.SetDock(error, Dock.Top); root.Children.Add(error);
        AutomationProperties.SetAutomationId(nativeSaveFeedback, "Save.Native.Status");
        DockPanel.SetDock(nativeSaveFeedback, Dock.Top); root.Children.Add(nativeSaveFeedback);

        legacyBody = new Grid(); AutomationProperties.SetAutomationId(legacyBody, "Layout.MainSplit");
        legacyBody.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 100 });
        legacyBody.ColumnDefinitions.Add(new() { Width = new GridLength(8) });
        legacyBody.ColumnDefinitions.Add(new() { Width = new GridLength(0), MaxWidth = 3000 }); legacyBody.ColumnDefinitions.Add(new() { Width = new GridLength(0) });
        legacyBody.ColumnDefinitions.Add(new() { Width = new GridLength(3, GridUnitType.Star), MinWidth = 100 });
        legacyLeft = new Grid(); AutomationProperties.SetAutomationId(legacyLeft, "Layout.Navigation");
        legacyLeft.RowDefinitions.Add(new() { Height = new GridLength(183), MinHeight = 40, MaxHeight = 2000 }); legacyLeft.RowDefinitions.Add(new() { Height = new GridLength(8) });
        legacyLeft.RowDefinitions.Add(new() { Height = new GridLength(0), MaxHeight = 2000 }); legacyLeft.RowDefinitions.Add(new() { Height = new GridLength(0) });
        legacyLeft.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 80 });
        legacyLeft.Children.Add(tree); AddSplitter(legacyLeft, false, 1, "Layout.TreeSplitter"); Grid.SetRow(list, 4); legacyLeft.Children.Add(list); legacyBody.Children.Add(legacyLeft);
        AddSplitter(legacyBody, true, 1, "Layout.DocumentSplitter"); AddSplitter(legacyBody, true, 3, "Layout.MessageSideSplitter");
        AddSplitter(legacyLeft, false, 3, "Layout.MessageListSplitter");
        legacyRight = new Grid(); AutomationProperties.SetAutomationId(legacyRight, "Layout.Document");
        // The same minimum reserved by viewport fitting also bounds live pointer/keyboard resizing.
        legacyRight.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 160 });
        legacyRight.RowDefinitions.Add(new() { Height = new GridLength(0) }); legacyRight.RowDefinitions.Add(new() { Height = new GridLength(0), MaxHeight = 2000 });
        var document = new DockPanel(); card.FontSize = 11; card.LineHeight = double.NaN; card.Margin = new Thickness(2); card.MaxHeight = 36;
        DockPanel.SetDock(card, Dock.Top); document.Children.Add(card); document.Children.Add(viewer); legacyRight.Children.Add(document);
        AddSplitter(legacyRight, false, 1, "Layout.MessageBottomSplitter"); Grid.SetColumn(legacyRight, 4); legacyBody.Children.Add(legacyRight);
        legacyBody.SizeChanged += (_, _) => FitWorkspaceTracks();
        root.Children.Add(legacyBody); ApplyMessagePlacement(); ApplyLegacyMainMenu(menu);
        return root;
    }

    /// <summary>Identifies the actual neighboring panels rather than an optional hidden message track.</summary>
    private void AddSplitter(Grid owner, bool vertical, int track, string id)
    {
        int first = track - 1;
        int second = id is "Layout.DocumentSplitter" or "Layout.TreeSplitter" ? 4 : track + 1;
        var splitter = new WorkspacePanelSplitter(owner, vertical, first, second, id, () => QueueLayoutCapture(id), logger);
        if (vertical) Grid.SetColumn(splitter, track); else Grid.SetRow(splitter, track);
        owner.Children.Add(splitter);
    }

    /// <summary>Moves the existing message View into source placements 0/1/2; hiding releases its allocated track.</summary>
    private void ApplyMessagePlacement()
    {
        if (legacyBody is null || legacyLeft is null || legacyRight is null || messagePane is null) return;
        if (messagePane.Parent is Panel previousOwner) previousOwner.Children.Remove(messagePane);
        bool visible = model.Messages?.IsVisible == true;
        var layout = display.Current.Layout;
        if (displayReady && layout.MessagesVisible != visible) display.SetLayout(layout with { MessagesVisible = visible });
        // The modern pane includes an 18-DIP pager. Its two header/body rows must remain scrollable and readable.
        // This is a visual minimum only; hidden placements retain their separately captured local dimensions.
        legacyLeft.RowDefinitions[2].MinHeight = visible && messagePlacement == 0 ? 64 : 0;
        legacyBody.ColumnDefinitions[2].MinWidth = visible && messagePlacement == 1 ? 100 : 0;
        legacyRight.RowDefinitions[2].MinHeight = visible && messagePlacement == 2 ? 64 : 0;
        legacyLeft.RowDefinitions[2].Height = new GridLength(visible && messagePlacement == 0 ? Math.Max(64, layout.ListMessageHeight) : 0);
        legacyLeft.RowDefinitions[3].Height = new GridLength(visible && messagePlacement == 0 ? 8 : 0);
        legacyBody.ColumnDefinitions[2].Width = new GridLength(visible && messagePlacement == 1 ? layout.SideMessageWidth : 0);
        legacyBody.ColumnDefinitions[3].Width = new GridLength(visible && messagePlacement == 1 ? 8 : 0);
        legacyRight.RowDefinitions[1].Height = new GridLength(visible && messagePlacement == 2 ? 8 : 0);
        legacyRight.RowDefinitions[2].Height = new GridLength(visible && messagePlacement == 2 ? Math.Max(64, layout.BottomMessageHeight) : 0);
        messagePane.Margin = new Thickness(0); messagePane.Height = double.NaN; Grid.SetRow(messagePane, 0); Grid.SetColumn(messagePane, 0);
        switch (messagePlacement)
        {
            case 0: Grid.SetRow(messagePane, 2); legacyLeft.Children.Add(messagePane); break;
            case 1: Grid.SetColumn(messagePane, 2); legacyBody.Children.Add(messagePane); break;
            case 2: Grid.SetRow(messagePane, 2); legacyRight.Children.Add(messagePane); break;
        }
        FitWorkspaceTracks();
    }

    /// <summary>Fits fixed panels to the current body while preserving the separately saved manual intent.</summary>
    /// <remarks>Only outer geometry/placement invokes this adapter. Temporary minimum-window fitting is never
    /// captured as a new preference; only a completed pointer/keyboard splitter gesture commits its named track.</remarks>
    private void FitWorkspaceTracks()
    {
        if (legacyBody is null || legacyLeft is null || legacyRight is null || !displayReady ||
            legacyBody.ActualWidth <= 0 || legacyBody.ActualHeight <= 0) return;
        var fitted = WorkspaceViewportLayout.Fit(display.Current.Layout, legacyBody.ActualWidth, legacyBody.ActualHeight);
        legacyLeft.RowDefinitions[0].Height = new(fitted.TreeHeight);
        legacyLeft.RowDefinitions[2].Height = new(fitted.ListMessageHeight);
        legacyBody.ColumnDefinitions[2].Width = new(HasSingleMainSelection && messagePlacement == 1 && model.Messages?.IsVisible == true ? fitted.SideMessageWidth : 0);
        legacyRight.RowDefinitions[2].Height = new(fitted.BottomMessageHeight);
    }

    /// <summary>Builds the original top-menu order and places migrated commands in their original groups.</summary>
    /// <remarks>Unavailable feature commands remain disabled and named in the migration plan. Icon/font parity is unverified.</remarks>
    private Menu CreateLegacyMenu()
    {
        var menu = new Menu(); AutomationProperties.SetAutomationId(menu, "Archive.Menu");
        MenuItem Group(string title, string id) { var item = new MenuItem { Header = title }; AutomationProperties.SetAutomationId(item, id); menu.Items.Add(item); return item; }
        void Item(MenuItem owner, string text, string id, Func<Task>? action, Button? capability = null)
        {
            var item = new MenuItem { Header = text, IsEnabled = action is not null }; AutomationProperties.SetAutomationId(item, id);
            item.Icon = CommandIcons.Create(id);
            if (capability is not null) item.Command = capability.Command;
            else if (id is "Menu.PagePrevious" or "Menu.PageNext" or "Menu.ZoomIn" or "Menu.ZoomOut")
                item.Command = id switch
                {
                    "Menu.PagePrevious" => model.Preview?.PreviousCommand,
                    "Menu.PageNext" => model.Preview?.NextCommand,
                    "Menu.ZoomIn" => model.Preview?.ZoomInCommand,
                    _ => model.Preview?.ZoomOutCommand
                };
            else if (action is not null) item.Command = shell.Register(id, action);
            owner.Items.Add(item);
        }
        void Separator(MenuItem owner) => owner.Items.Add(new Separator());
        var doc = Group("Документ", "Menu.Document");
        Item(doc, "Открыть файл…", "Menu.OpenFile", editingResources is DocumentEditingRuntime ? PickExternalFileAsync : null);
        Item(doc, "Создать новый документ по эл. форме…", "Menu.NewForm", formWorkflowFactory is null ? null : () => OpenFormWorkflowAsync(ElectronicFormEntryKind.New)); Item(doc, "Сканировать новый документ…", "Menu.Scan", null); Separator(doc);
        Item(doc, "Найти…", "Menu.Search", OpenSearchAsync, searchDocuments); Item(doc, "Найти по коду…", "Menu.FindDocument", OpenIdSearchAsync, findDocument); Separator(doc);
        Item(doc, "Сохранить новый документ в архив…", "Menu.Save", nativeSave is null ? null : OpenNativeSaveAsync); Item(doc, "Добавить эл. форму текущему документу…", "Menu.AddForm", formWorkflowFactory is null ? null : () => OpenFormWorkflowAsync(ElectronicFormEntryKind.Existing)); Separator(doc);
        Item(doc, "Выгрузить изображения из файла…", "Menu.LocalImageOutput", localOutputFactory is null ? null : OpenLocalOutputAsync);
        Item(doc, "Сохранить выбранные изображения из архива…", "Menu.ArchiveImageOutput", archiveOutputFactory is null ? null : OpenArchiveOutputAsync);
        Item(doc, "Добавить изображение к текущему документу…", "Menu.NativeRendition", nativeSave is null ? null : OpenNativeRenditionAsync);
        Item(doc, "Сканировать в текущий документ…", "Menu.ScannerAdd", featureEntries?.ScannerAdd is null ? null : OpenNativeScannerAddAsync);
        Item(doc, "Проверить незавершённые сохранения…", "Menu.NativeRecovery", nativeSave is null ? null : OpenNativeRecoveryAsync);
        Item(doc, "Проверить архивную операцию по идентификатору…", "Menu.NativeExactRecovery",
            nativeSave is null && featureEntries?.NativeImageDeleteRecovery is null && featureEntries?.NativeArchiveMutationRecovery is null ? null : OpenNativeExactRecoveryAsync);
        Item(doc, "Копировать в новое изображение…", "Menu.NativeCopy", NativeCopyFactory is null ? null : OpenNativeCopyAsync);
        Item(doc, "Удалить текущее изображение…", "Menu.NativeImageDelete", NativeImageDeleteFactory is null ? null : OpenNativeImageDeleteAsync);
        Item(doc, "Удалить документ…", "Menu.NativeDocumentDelete", NativeArchiveMutationFactory is null ? null : () => OpenNativeArchiveMutationAsync(DocumentArchiveReviewKind.DocumentDelete));
        Item(doc, "Удалить электронную форму…", "Menu.NativeElectronicDelete", NativeArchiveMutationFactory is null ? null : () => OpenNativeArchiveMutationAsync(DocumentArchiveReviewKind.ElectronicFormDelete));
        Item(doc, "Объединить два выделенных документа…", "Menu.NativeMerge", NativeArchiveMutationFactory is null ? null : () => OpenNativeArchiveMutationAsync(DocumentArchiveReviewKind.Merge));
        Item(doc, "Размещение в рабочих папках…", "Archive.WorkPlaces", () => OpenDocumentWorkAsync(workspace.Details?.DocumentId), workPlaces);
        Item(doc, "Изменить расположения…", "Archive.EditWork", () => OpenWorkBatchAsync(false), editWork);
        Item(doc, "Завершить работу с документом", "Archive.EndWork", () => OpenWorkBatchAsync(true), endWork); Separator(doc);
        Item(doc, "Добавить в общую папку…", "SharedFolder.Add", () => OpenSharedMembershipAsync(true), sharedAddCommand);
        Item(doc, "Удалить из общей папки…", "SharedFolder.Remove", () => OpenSharedMembershipAsync(false), sharedRemoveCommand); Separator(doc);
        Item(doc, "Открыть в новом окне (Ctrl+W)", "Menu.NewWindow", documentWindowFactory is null ? null : OpenCurrentDocumentAsync);
        Item(doc, "Свойства…", "Menu.Properties", propertiesWindowFactory is null ? null : OpenPropertiesAsync); Separator(doc); Item(doc, "Выход из программы", "Menu.Exit", () => { RequestExit(); return Task.CompletedTask; });
        var view = Group("Вид", "Menu.View"); Item(view, "Обновить", "Menu.Refresh", workspace.RefreshAsync, refresh);
        Item(view, "Очистить выделение", "Menu.ClearSelection", workspace.ClearSelectionAsync);
        Item(view, "Группировка…", "Menu.Grouping", OpenCatalogGroupingAsync); Item(view, "Фильтр…", "Menu.Filter", OpenCatalogFilterAsync); Separator(view);
        Item(view, "Отображать сообщения", "Menu.ShowMessages", model.Messages is null ? null : () => model.Messages.SetVisibleAsync(!model.Messages.IsVisible));
        var page = new MenuItem { Header = "Страница" }; view.Items.Add(page);
        Item(page, "Предыдущая", "Menu.PagePrevious", () => model.Preview?.ChangePageAsync(-1) ?? Task.CompletedTask);
        Item(page, "Следующая", "Menu.PageNext", () => model.Preview?.ChangePageAsync(1) ?? Task.CompletedTask);
        var scale = new MenuItem { Header = "Масштаб" }; view.Items.Add(scale); Item(scale, "Увеличить масштаб", "Menu.ZoomIn", () => model.Preview?.ZoomAsync(1) ?? Task.CompletedTask);
        Item(scale, "Уменьшить масштаб", "Menu.ZoomOut", () => model.Preview?.ZoomAsync(-1) ?? Task.CompletedTask);
        Group("Заметки", "Menu.Notes"); var settings = Group("Настройки", "Menu.Settings");
        Item(settings, "Язык интерфейса…", "Menu.Language", language is null ? null : OpenLanguageAsync);
        Item(settings, "Сообщения и подтверждения…", "Menu.MessageSettings", null);
        Item(settings, "Списки рассылки…", "Archive.MailingLists", OpenMailingListsAsync, mailingLists);
        Item(settings, "Правила рабочей папки…", "Menu.FolderRules", OpenFolderRulesAsync, folderRulesCommand);
        Item(settings, "Общий доступ к рабочей папке…", "Menu.SharedAccess", OpenSharedAccessAsync, sharedAccessCommand);
        Item(settings, "Свойства общей папки…", "Menu.SharedProperties", () => OpenSharedMembershipAsync(null), sharedPropertiesCommand);
        Item(settings, "Настройка колонок…", "Menu.Columns", OpenColumnsAsync);
        Item(settings, "Сбросить колонки…", "Menu.ResetColumns", ResetNativeDocumentColumnsAsync);
        var placement = new MenuItem { Header = "Отображение сообщений…" }; AutomationProperties.SetAutomationId(placement, "Messages.Placement"); settings.Items.Add(placement);
        string[] names = ["Под каталогом", "Слева от документа", "Под документом"];
        for (int i = 0; i < names.Length; i++) { int value = i; Item(placement, names[i], $"Messages.Placement.{i}", () => ChangeMessagePlacementAsync(value)); }
        var go = Group("Перейти…", "Menu.Goto"); Item(go, "в рабочую папку", "Menu.GotoWork", () => model.SelectedFolder is { } folder ? workspace.SelectAsync(folder) : Task.CompletedTask);
        Item(go, "к найденным документам", "Menu.GotoFound", () => OwnEmployeeId is { } employee ? workspace.ShowFoundAsync(employee) : Task.CompletedTask);
        Item(go, "в архив документов", "Menu.GotoCatalog", () => workspace.GoToCatalogAsync(workspace.Details?.DocumentId));
        Item(go, "Назад", "Catalog.Back", workspace.BackAsync);
        Item(go, "к входящим факсам", "Menu.GotoFax", featureEntries?.Fax is null && featureEntries?.NativeFaxIncoming != true && featureEntries?.ExternalFolders is null ? null : () => OpenNativeFaxAsync(FaxDirection.Incoming));
        Item(go, "к исходящим факсам", "Menu.GotoFaxOut", featureEntries?.NativeFaxOutgoing != true && featureEntries?.ExternalFolders is null ? null : () => OpenNativeFaxAsync(FaxDirection.Outgoing));
        Item(go, "к сканированным документам", "Menu.GotoScan", featureEntries?.ExternalFolders is not null ? () => OpenExternalFoldersAsync(DocView.Application.LegacyWorkspaceContext.Scaner) : featureEntries?.Incoming is null ? null : () => OpenFeatureAsync("Incoming", featureEntries.Incoming));
        Item(go, "Сканировать с устройства…", "Menu.Scanner", featureEntries?.Scanner is null ? null : () => OpenFeatureAsync("Scanner", featureEntries.Scanner));
        var send = Group("Отправить…", "Menu.Send"); Item(send, "изображение или электронную форму на печать", "Menu.Print",
            featureEntries?.Print is null && featureEntries?.NativePrint is null && featureEntries?.NativeElectronicFormPrint is null ? null : OpenNativePrintAsync);
        Item(send, "сообщение сотруднику…", "Archive.SendMessage", OpenSendAsync, sendMessage);
        Item(send, "выделенные документы по эл.почте…", "Menu.Email", featureEntries?.Mail is null && featureEntries?.NativeMail is null && featureEntries?.NativeMailSelection is null ? null : () => OpenNativeMailAsync(false));
        Item(send, "переписка по изображению…", "Menu.MailHistory", featureEntries?.MailHistory is null && featureEntries?.NativeMailHistory is null ? null : () => OpenNativeMailAsync(true));
        var links = Group("Связать…", "Menu.Link");
        Item(links, "Выбрать документ…", "Menu.LinkDocument", linkEditorFactory is null ? null : () => OpenLinksCoreAsync(true));
        Item(links, "Создать дочернюю эл. форму…", "Menu.ChildForm", formWorkflowFactory is null ? null : () => OpenFormWorkflowAsync(ElectronicFormEntryKind.Child));
        var folderMenu = Group("Папка", "Menu.Folder"); Item(folderMenu, "Подключить папку на диске…", "Menu.DiskFolder", () => OpenExternalFoldersAsync(DocView.Application.LegacyWorkspaceContext.SystemFolder));
        Item(folderMenu, "Добавить файлы из папки в текущий документ…", "Menu.IncomingAdd", featureEntries?.IncomingAdd is null ? null : OpenIncomingAddAsync);
        var help = Group("?", "Menu.Help");
        Item(help, "Справка…", "Menu.LegacyHelp", featureEntries?.NativeHelp is null ? null : OpenNativeHelpAsync);
        if (simulateNotificationAction is not null) Item(help, "Тестовый стенд: внешнее изменение", "Notifications.Simulate", simulateNotificationAction);
        foreach (MenuItem group in menu.Items) if (!group.HasItems) group.IsEnabled = false;
        return menu;
    }

    /// <summary>Opens the source-shaped grouping editor; settings changes go through the catalog's CAS write.</summary>
    private Task OpenCatalogGroupingAsync() => OpenCatalogPreferencesAsync(CatalogPreferencesPage.Grouping);
    /// <summary>Opens the source-shaped document-date radio editor; untouched archive date is preserved.</summary>
    private Task OpenCatalogFilterAsync() => OpenCatalogPreferencesAsync(CatalogPreferencesPage.DocumentDate);
    /// <summary>Opens the source MenuList workflow; add is applied only after the popup has drained and actually closed.</summary>
    private Task OpenLinksAsync() => OpenLinksCoreAsync(false);
    private readonly Func<DocumentLinkScope, Window, DocumentLinksViewModel>? linkEditorFactory;
    private async Task OpenLinksCoreAsync(bool create)
    {
        if (closing || catalogDialog is not null || workWindow is not null || (create ? !shell.CanOpenDocumentProperties : !workspace.HasDocumentLinks) || workspace.Details is not { } details || workspace.ReadContext is not { } context || linksButton is null) return;
        var dialog = new DocumentLinksWindow(workspace.Catalog.CreateLinkPopup(context, details.DocumentId), linksButton,
            documentWindowFactory is null ? null : id => OpenDocumentAsync(new DocumentNodeContext(details.DocumentId), id),
            linkEditorFactory is null ? null : owner => linkEditorFactory(new(context, details.DocumentId), owner), PublishDocumentMutation, create,
            id => CaptureDocumentHttpLink60(id), CaptureExistingDocumentTargets60)
        { Owner = this }; catalogDialog = dialog; UpdateState();
        bool pin = await dialog.PickAsync(); catalogDialog = null;
        if (!closing && pin) await workspace.PinAndSelectAsync(details.DocumentId); UpdateState();
    }
    private async Task OpenCatalogPreferencesAsync(CatalogPreferencesPage page)
    {
        if (closing || catalogDialog is not null || workWindow is not null) return;
        if (workspace.Catalog.Preferences is null) await workspace.Catalog.RefreshAsync();
        if (closing) return;
        if (workspace.Catalog.Preferences is not { } prefs) { await OpenCurrentOrganizationAsync(); return; }
        var dialog = new CatalogPreferencesWindow(prefs, page) { Owner = this }; catalogDialog = dialog; UpdateState();
        try
        {
            var selected = await dialog.EditAsync(); catalogDialog = null;
            if (!closing && selected is not null) await workspace.SaveCatalogPreferencesAsync(selected, prefs);
        }
        finally { catalogDialog = null; UpdateState(); }
    }

    /// <summary>Uses the legacy root-context archive selector; no settings row is created by catalog reads.</summary>
    private async Task OpenCurrentOrganizationAsync()
    {
        if (closing || catalogDialog is not null || workWindow is not null || workspace.Catalog.IsBusy) return;
        if (workspace.Catalog.EmployeeId is null) await workspace.Catalog.RefreshAsync();
        if (closing || workspace.Catalog.EmployeeId is null) return;
        var snapshot = workspace.Catalog.Preferences;
        var controller = lookupFactory(LookupKind.CurrentOrganization, snapshot?.CurrentOrganizationId?.ToString() ?? (snapshot is null ? "" : "0"), LookupValueFormat.Ids, false);
        var dialog = new CurrentOrganizationWindow(controller) { Owner = this }; catalogDialog = dialog; UpdateState();
        try
        {
            int? choice = await dialog.PickAsync(); catalogDialog = null;
            if (closing || choice is null) return;
            var prefs = snapshot ?? new CatalogPreferences(choice == 0 ? null : choice);
            var changed = new CatalogPreferences(choice == 0 ? null : choice, prefs.Grouping, prefs.IncludeSublevels, prefs.DocumentDateFilter, prefs.ArchiveDateFilter);
            await workspace.SaveCatalogPreferencesAsync(changed, snapshot);
        }
        finally { catalogDialog = null; UpdateState(); }
    }

    /// <summary>Uses the archive root's original Select archive command and typed folders' Share command.</summary>
    private void PrepareCatalogContextMenu(ContextMenu menu, CatalogNavigationNode node)
    {
        menu.Items.Clear();
        void Add(string name, string id, Func<Task> action, bool enabled)
        { var item = new MenuItem { Header = name, IsEnabled = enabled }; AutomationProperties.SetAutomationId(item, id); item.Click += async (_, _) => await RunAsync(action); menu.Items.Add(item); }
        bool idle = !closing && !workspace.Catalog.IsBusy && catalogDialog is null;
        if (node.Item.Path == CatalogPath.Root) Add("Выбор архива…", "Catalog.SelectOrganization", OpenCurrentOrganizationAsync, idle);
        else if (node.Item.Path.TypeId is not null && (node.Item.Path.PersonId is not null || workspace.Catalog.Preferences?.CurrentOrganizationId is not null))
            Add("Передать архивную папку…", "Catalog.Share", () => OpenCatalogShareAsync(node), idle && !workspace.Catalog.RequiresReconciliation);
        if (node.Offset > 0) Add("Предыдущие элементы", "Catalog.PreviousChildren", () => workspace.Catalog.ChildrenAsync(node, Math.Max(0, node.Offset - 100)), idle);
        if (node.HasMore) Add("Следующие элементы", "Catalog.NextChildren", () => workspace.Catalog.ChildrenAsync(node, node.Offset + 100), idle);
    }
    /// <summary>Captures the folder before the detached recipient picker, then asks to confirm precisely that snapshot.</summary>
    private async Task OpenCatalogShareAsync(CatalogNavigationNode node)
    {
        if (closing || catalogDialog is not null || workspace.Catalog.IsBusy || workspace.Catalog.Preferences is not { } prefs) return;
        var captured = node.Item.Path;
        var picker = new LookupWindow(lookupFactory(LookupKind.Employee, "", LookupValueFormat.Ids, false)) { Owner = this }; catalogDialog = picker; UpdateState();
        try
        {
            var picked = await picker.PickAsync(); catalogDialog = null;
            if (closing || workspace.Catalog.RequestCapturedRecipient(captured, prefs, picked) is not { } recipient) return;
            var confirm = new CatalogShareWindow(workspace.Catalog, node.Caption, recipient) { Owner = this }; catalogDialog = confirm; UpdateState();
            await confirm.CompleteAsync();
        }
        finally { catalogDialog = null; UpdateState(); }
    }
}

