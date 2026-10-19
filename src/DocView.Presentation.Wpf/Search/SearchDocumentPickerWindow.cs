using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный SelectDocUniversal: заголовок запроса, верхняя таблица результатов, лица и связи слева, просмотрщик справа.</summary>
/// <remarks>Owns the read-only picker and surface. Explicit paging bounds lists; virtualized containers realize
/// visible rows only. Every event awaits an observed controller task; close cancels/drains before completion.
/// The selected anchor and linked preview are separate (DIV-051). New-window opening is a supplied B10 capability.</remarks>
internal sealed class SearchDocumentPickerWindow : Window, IOwnedLookupWindow
{
    private readonly SearchDocumentPickerViewModel controller;
    private readonly SearchDocumentPickerSurface surface;
    private readonly DataGrid documents;
    private readonly ListBox people;
    private readonly TreeView links;
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock previewCaption = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly DocumentContentSurface? contentSurface;
    private DatabaseWaitCursor.PanelRegistration? listWait;
    private readonly List<IDisposable> waitBindings = [];
    internal DocumentContentSurface? OverlaySurface => contentSurface;
    private readonly ILogger logger;
    private readonly Button ok, open, refresh;
    private readonly Func<DocumentReadContext, int, CancellationToken, Task>? openDocument;
    private readonly CancellationTokenSource lifetime = new();
    private readonly SearchWindowShutdown shutdown;
    private IReadOnlyList<FoundDocument>? rows;
    private readonly IncrementalRows59<FoundDocument> visibleRows = new();
    private readonly IncrementalGrid59 incremental;
    private IncrementalGrid59? linkPaging59;
    private DocumentLinkPopupViewModel? observedLinks;
    private bool closing, rendering;
    private long selectionRevision;
    private Task externalTask = Task.CompletedTask;
    private IAsyncDisposable? notifications;
    private Task initial = Task.CompletedTask;
    /// <summary>Заново проверенный единственный выбор; null при отмене и повторе.</summary>
    internal DocumentDetails? SelectedDocument { get; private set; }
    /// <summary>Только явная кнопка Edit возвращает к точному исходному черновику запроса.</summary>
    internal bool Retry { get; private set; }
    internal SearchDocumentPickerWindow(SearchDocumentPickerViewModel controller, SearchDocumentPickerSurface surface,
        string summary, Func<DocumentReadContext, int, CancellationToken, Task>? openDocument = null,
        Func<PreviewViewModel, DocumentContentSurface>? contentFactory = null, ILogger? logger = null)
    {
        this.controller = controller; this.surface = surface; this.openDocument = openDocument;
        this.logger = logger ?? NullLogger.Instance;
        shutdown = new(CleanupAsync, action => Dispatcher.BeginInvoke(action), Close);
        Title = "Выбор документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 616; Height = 588; MinWidth = 606; MinHeight = 574;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "Found.DocumentPicker.Window");
        var root = new Grid { Background = InterfaceBrushes.Control }; Content = root;
        int lines = summary.Count(x => x == '\n') + 1;
        root.RowDefinitions.Add(new() { Height = new GridLength(Math.Clamp(lines * 15 + 20, 38, 120)) });
        root.RowDefinitions.Add(new() { Height = new GridLength(184), MinHeight = 70 });
        root.RowDefinitions.Add(new() { Height = new GridLength(1) });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 100 });
        root.RowDefinitions.Add(new() { Height = new GridLength(48) });
        // Сохраняет исходные запрос и действия над DocGrid, оставляя обе команды видимыми при прежней минимальной ширине.
        var header = new Grid { Margin = new Thickness(8) }; root.Children.Add(header);
        header.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new() { Width = GridLength.Auto }); header.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        var text = new TextBlock { Text = summary, TextWrapping = TextWrapping.Wrap };
        var scroll = new ScrollViewer
        {
            Content = text,
            Focusable = true,
            IsTabStop = true,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        header.Children.Add(scroll);
        AutomationProperties.SetAutomationId(scroll, "Found.DocumentPicker.Summary");
        DialogCaptions.Name(scroll, "Условия поиска");
        var edit = DialogCaptions.Static(new Button { Content = "Изменить", Width = 75, Height = 23, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top }, ContentControl.ContentProperty);
        Grid.SetColumn(edit, 1); header.Children.Add(edit);
        AutomationProperties.SetAutomationId(edit, "Found.DocumentPicker.Edit"); edit.Click += (_, _) => { Retry = true; Close(); };
        open = DialogCaptions.Static(new Button { Content = "Открыть в новом окне", Width = 155, Height = 23, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top }, ContentControl.ContentProperty);
        Grid.SetColumn(open, 2); header.Children.Add(open);
        AutomationProperties.SetAutomationId(open, "Found.DocumentPicker.Open");
        open.ToolTip = openDocument is null ? "Отдельное окно документа относится к этапу B10." : null;
        open.Click += (_, _) => { if (openDocument is not null && controller.Details is { } card) { open.IsEnabled = false; externalTask = OpenAsync(card.DocumentId); } };

        documents = new DataGrid
        {
            AutoGenerateColumns = false,
            IsReadOnly = true,
            SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = false,
            HeadersVisibility = DataGridHeadersVisibility.Column,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            Margin = new Thickness(6, 0, 6, 6)
        };
        DocumentRowSelection60.Apply(documents);
        Column("Код Документа", nameof(FoundDocument.DocumentId), 60); Column("Название документа", nameof(FoundDocument.Title), 75);
        Column("Дата Документа", nameof(FoundDocument.DocumentDate), 68, "dd.MM.yyyy"); Column("Номер Документа", nameof(FoundDocument.Number), 75);
        Column("Описание", nameof(FoundDocument.Description), 200);
        void Column(string title, string path, int width, string? format = null) => documents.Columns.Add(new DataGridTextColumn
        {
            Header = title,
            Binding = new Binding(path) { StringFormat = format },
            Width = width
        });
        AutomationProperties.SetAutomationId(documents, "Found.DocumentPicker.Documents");
        var rowStyle = new Style(typeof(DataGridRow)); rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,
            new Binding(nameof(FoundDocument.DocumentId)) { StringFormat = "Found.DocumentPicker.Document.{0}" })); documents.RowStyle = rowStyle;
        var documentGroup = DialogCaptions.Static(new GroupBox { Header = "Документы", Content = documents }, System.Windows.Controls.HeaderedContentControl.HeaderProperty); Grid.SetRow(documentGroup, 1); root.Children.Add(documentGroup);
        var horizontal = new GridSplitter
        {
            Height = 1,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext
        };
        DialogCaptions.Name(horizontal, "Изменить размер панелей"); Grid.SetRow(horizontal, 2); root.Children.Add(horizontal);
        var lower = new Grid(); lower.ColumnDefinitions.Add(new() { Width = new GridLength(296), MinWidth = 100 });
        lower.ColumnDefinitions.Add(new() { Width = new GridLength(3) }); lower.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 100 });
        Grid.SetRow(lower, 3); root.Children.Add(lower);
        var left = new Grid(); left.RowDefinitions.Add(new() { Height = new GridLength(152), MinHeight = 35 });
        left.RowDefinitions.Add(new() { Height = new GridLength(1) }); left.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 35 }); lower.Children.Add(left);
        people = new ListBox { DisplayMemberPath = nameof(LookupEntry.Caption), Margin = new Thickness(1, 0, 1, 1) }; TypeSelectionWindow.Virtualize(people);
        AutomationProperties.SetAutomationId(people, "Found.DocumentPicker.People"); left.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Лица", Content = people }, System.Windows.Controls.HeaderedContentControl.HeaderProperty));
        var peopleSplitter = new GridSplitter
        {
            Height = 1,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext
        }; DialogCaptions.Name(peopleSplitter, "Изменить размер панелей"); Grid.SetRow(peopleSplitter, 1); left.Children.Add(peopleSplitter);
        links = new TreeView { Background = InterfaceBrushes.ControlLight, BorderThickness = new Thickness(0) };
        AutomationProperties.SetAutomationId(links, "Found.DocumentPicker.Links"); var linkGroup = DialogCaptions.Static(new GroupBox { Header = "Связи", Content = links }, System.Windows.Controls.HeaderedContentControl.HeaderProperty);
        DialogCaptions.Name(links, "Связи документа");
        Grid.SetRow(linkGroup, 2); left.Children.Add(linkGroup); ConfigureLinks();
        var vertical = new GridSplitter
        {
            Width = 3,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext
        }; DialogCaptions.Name(vertical, "Изменить размер панелей"); Grid.SetColumn(vertical, 1); lower.Children.Add(vertical);
        var viewer = new DockPanel(); Grid.SetColumn(viewer, 2); lower.Children.Add(viewer);
        DockPanel.SetDock(previewCaption, Dock.Top); viewer.Children.Add(previewCaption);
        // Вложенный диалог выбора только для чтения заимствует ту же сборку просмотра, что и главное и отдельные окна.
        // Его точная область запроса и отношений остаётся у независимого от среды представления выбора.
        if (surface.Preview is { } previewModel)
        {
            contentSurface = contentFactory?.Invoke(previewModel) ?? new DocumentContentSurface(previewModel, this.logger);
            contentSurface.OverlayRefresher = surface.RefreshOverlaysAsync;
            viewer.Children.Add(contentSurface);
        }
        else viewer.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Просмотр изображения недоступен на этом стенде.", TextWrapping = TextWrapping.Wrap }, TextBlock.TextProperty));
        var footer = new Grid(); Grid.SetRow(footer, 4); root.Children.Add(footer);
        status.Margin = new Thickness(8, 5, 260, 0); status.VerticalAlignment = VerticalAlignment.Top; footer.Children.Add(status);
        AutomationProperties.SetAutomationId(status, "Found.DocumentPicker.Status");
        refresh = DialogCaptions.Static(new Button { Content = "Обновить", Width = 75, Height = 23, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 13, 178, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(refresh, "Found.DocumentPicker.Refresh"); footer.Children.Add(refresh);
        refresh.Click += async (_, _) => { if (!closing && !controller.IsBusy && !controller.IsAccepting) { await ChangePageAsync(0); incremental?.Retry(); } };
        var actions = new Canvas { Width = 170, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(actions);
        ok = new Button { Content = "OK", Width = 75, Height = 23, IsDefault = true }; Canvas.SetTop(ok, 13); actions.Children.Add(ok);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", Width = 75, Height = 23, IsCancel = true }, ContentControl.ContentProperty); Canvas.SetLeft(cancel, 85); Canvas.SetTop(cancel, 13); actions.Children.Add(cancel);
        AutomationProperties.SetAutomationId(ok, "Found.DocumentPicker.OK"); AutomationProperties.SetAutomationId(cancel, "Found.DocumentPicker.Cancel");
        ok.Click += async (_, _) => await AcceptAsync(); cancel.Click += (_, _) => Close();
        documents.SelectionChanged += async (_, _) => { if (!closing && !rendering) await SelectAsync((documents.SelectedItem as FoundDocument)?.DocumentId); };
        documents.MouseDoubleClick += async (_, _) => { if (controller.CanAccept) await AcceptAsync(); };
        documents.ItemsSource = visibleRows.Items;
        incremental = new(documents, () => !closing && !controller.IsBusy && !controller.IsAccepting && controller.HasMore,
            () => controller.Documents.Count, () => controller.LoadMoreAsync(lifetime.Token),
            error => this.logger.LogWarning(error, "Document picker incremental read failed"));
        AttachPaging(people, () => surface.PeopleOffset, () => surface.HasMorePeople, surface.PeoplePageAsync);
        listWait = DatabaseWaitCursor.RegisterPanel(documents, "List");
        waitBindings.Add(listWait.Bind(surface, "List")); waitBindings.Add(listWait.Bind(controller, "List"));
        controller.PropertyChanged += Changed; surface.PropertyChanged += Changed;
        if (surface.Preview is { } preview) preview.PropertyChanged += Changed;
        Loaded += async (_, _) => { initial = InitializeAsync(); await initial; };
        Closed += (_, _) => shutdown.NotifyClosed(); Update();
    }
    private async Task InitializeAsync() { if (!controller.Loaded) await controller.LoadPageAsync(token: lifetime.Token); if (!closing) Update(); }
    /// <summary>Подключает ограниченную регистрацию уведомлений и файлов основного владельца до Show; завершением владеет данное представление.</summary>
    internal void AttachNotifications(IAsyncDisposable registration)
    { if (notifications is not null || closing) throw new InvalidOperationException("Picker registration is already attached or closed."); notifications = registration; }
    private void ConfigureLinks()
    {
        linkPaging59 = new(links, () => !closing && surface.Links is { IsBusy:false, IncrementalTarget:not null },
            () => surface.Links?.LoadedNodeCount ?? 0, () => surface.Links?.LoadMoreAsync() ?? Task.CompletedTask,
            error => logger.LogWarning(error,"Picker link incremental read failed"));
        var style = new Style(typeof(TreeViewItem));
        style.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(nameof(DocumentLinkPopupNode.Caption))));
        style.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(DocumentLinkPopupNode.Children))));
        style.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(DocumentLinkPopupNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentLinkPopupNode.AutomationId))));
        links.Resources[typeof(TreeViewItem)] = style; VirtualizingPanel.SetIsVirtualizing(links, true);
        VirtualizingPanel.SetVirtualizationMode(links, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(links, new VirtualizationCacheLength(0));
        links.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(async (_, args) =>
        { if (!closing && surface.Links is { } current && args.OriginalSource is TreeViewItem { DataContext: DocumentLinkPopupNode node } && !node.IsPlaceholder) await current.ExpandAsync(node); }));
        links.SelectedItemChanged += async (_, _) =>
        {
            if (closing || rendering) return;
            if (links.SelectedItem is DocumentLinkPopupNode { Item.DocumentId: { } id } node) await surface.PreviewRelatedAsync(id, node.Direction);
            else await surface.RestorePreviewAsync();
        };
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize }; links.ContextMenu = menu;
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear(); if (surface.Links is not { } current || links.SelectedItem is not DocumentLinkPopupNode node || node.IsPlaceholder) return;
            var item = new MenuItem { Header = "Повторить дозагрузку", IsEnabled = current.IncrementalTarget is not null };
            item.Click += (_, _) => linkPaging59.Retry(); menu.Items.Add(item);
        };
    }
    private static void AttachPaging(Control control, Func<int> offset, Func<bool> more, Func<int, Task> load)
    {
        var menu = new ContextMenu { FontFamily = control.FontFamily, FontSize = control.FontSize }; control.ContextMenu = menu;
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear(); Add("Обновить", true, offset()); Add("Предыдущие элементы", offset() > 0, Math.Max(0, offset() - 100)); Add("Следующие элементы", more(), offset() + 100);
            void Add(string caption, bool enabled, int page) { var item = new MenuItem { Header = caption, IsEnabled = enabled }; item.Click += async (_, _) => await load(page); menu.Items.Add(item); }
        };
        control.PreviewKeyDown += async (_, args) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (args.Key == Key.PageDown && more()) { args.Handled = true; await load(offset() + 100); }
            else if (args.Key == Key.PageUp && offset() > 0) { args.Handled = true; await load(Math.Max(0, offset() - 100)); }
        };
    }
    private async Task SelectAsync(int? id)
    {
        long version = ++selectionRevision;
        await Task.WhenAll(surface.SelectAsync(controller.Context, null), controller.SelectAsync(id, lifetime.Token));
        if (!closing && version == selectionRevision && controller.Details is { } card) await surface.SelectAsync(controller.Context, card);
    }
    private async Task ChangePageAsync(int offset)
    { if (closing) return; selectionRevision++; await Task.WhenAll(surface.SelectAsync(controller.Context, null), controller.LoadPageAsync(offset, lifetime.Token)); }
    private async Task AcceptAsync()
    { if (closing) return; var choice = await controller.AcceptAsync(lifetime.Token); if (!closing && choice is not null) { SelectedDocument = choice; Close(); } }
    private async Task OpenAsync(int id)
    {
        try { await openDocument!(controller.Context, id, lifetime.Token); }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception) { if (!closing) status.Text = "Не удалось открыть отдельное окно документа."; }
        finally { if (!closing) Update(); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (closing) return; rendering = true;
        try
        {
            if (!ReferenceEquals(rows, controller.Documents)) { rows = controller.Documents; visibleRows.Set(rows); }
            documents.IsEnabled = (!controller.IsBusy || controller.IsAppending) && !controller.IsAccepting; ok.IsEnabled = controller.CanAccept;
            incremental.Update(controller.Context);
            refresh.IsEnabled = !controller.IsBusy && !controller.IsAccepting;
            open.IsEnabled = openDocument is not null && controller.CanAccept && externalTask.IsCompleted;
            people.ItemsSource = surface.People;
            if (!ReferenceEquals(observedLinks, surface.Links))
            { if (observedLinks is not null) observedLinks.PropertyChanged -= Changed; observedLinks = surface.Links; if (observedLinks is not null) observedLinks.PropertyChanged += Changed; links.ItemsSource = observedLinks?.Roots; }
            status.Text = controller.Status.Length > 0 ? controller.Status : surface.Status.Length > 0 ? surface.Status : surface.Links?.Status ?? ""; status.ToolTip = status.Text;
            previewCaption.Text = surface.PreviewCaption; previewCaption.ToolTip = surface.PreviewCaption;
            linkPaging59?.Update(surface.Links);
        }
        finally { rendering = false; }
    }
    internal Task ShowAsync() { Show(); return shutdown.Completion; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return shutdown.Completion; }
    protected override void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (!args.Cancel) args.Cancel = !shutdown.RequestClose();
    }
    /// <summary>Останавливает ввод и уведомления до завершения заимствованных привязок отображения и их собственных контроллеров.</summary>
    private async Task CleanupAsync()
    {
        closing = true; incremental.Dispose(); linkPaging59?.Dispose(); IsEnabled = false; lifetime.Cancel(); controller.PropertyChanged -= Changed; surface.PropertyChanged -= Changed;
        if (observedLinks is not null) observedLinks.PropertyChanged -= Changed;
        if (surface.Preview is { } preview) preview.PropertyChanged -= Changed;
        try
        {
            // Неуправляемый браузер и привязки миниатюр должны завершить операции до освобождения заимствованного права удержания предпросмотра.
            await SearchWindowShutdown.DrainAllAsync(
                () => notifications?.DisposeAsync().AsTask() ?? Task.CompletedTask,
                () => contentSurface?.DisposeAsync().AsTask() ?? Task.CompletedTask,
                () => Task.WhenAll(controller.DisposeAsync().AsTask(), surface.DisposeAsync().AsTask(), externalTask, initial));
        }
        catch (Exception error)
        {
            logger.LogWarning("Nested document picker cleanup failed: {ExceptionType}", error.GetType().Name);
            throw;
        }
        finally { foreach (var binding in waitBindings) binding.Dispose(); waitBindings.Clear(); listWait?.Dispose(); lifetime.Dispose(); }
    }
}
