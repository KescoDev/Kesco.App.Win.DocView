using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source SelectDocUniversal composition: query header, top result grid, people/links left and viewer right.</summary>
/// <remarks>Owns the read-only picker and surface. Explicit paging bounds lists; virtualized containers realize
/// visible rows only. Every event awaits an observed controller task; close cancels/drains before completion.
/// The selected anchor and linked preview are separate (DIV-051). New-window opening is a supplied B10 capability.</remarks>
internal sealed class SearchDocumentPickerWindow : Window, IOwnedLookupWindow
{
    private readonly SearchDocumentPickerController controller;
    private readonly SearchDocumentPickerSurface surface;
    private readonly DataGrid documents;
    private readonly ListBox people;
    private readonly TreeView links;
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock previewCaption = new() { TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock previewStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Image image = new() { Stretch = Stretch.Uniform };
    private readonly Button ok, open;
    private readonly Func<DocumentReadContext, int, CancellationToken, Task>? openDocument;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<FoundDocument>? rows;
    private PageFrame? frame;
    private DocumentLinkPopupController? observedLinks;
    private bool closing, allowClose, rendering;
    private long selectionRevision;
    private Task externalTask = Task.CompletedTask;
    /// <summary>Freshly revalidated single choice; null on Cancel/retry.</summary>
    internal DocumentDetails? SelectedDocument { get; private set; }
    /// <summary>Only an explicit Edit button returns to the exact original query draft.</summary>
    internal bool Retry { get; private set; }
    internal SearchDocumentPickerWindow(SearchDocumentPickerController controller, SearchDocumentPickerSurface surface,
        string summary, Func<DocumentReadContext, int, CancellationToken, Task>? openDocument = null)
    {
        this.controller = controller; this.surface = surface; this.openDocument = openDocument;
        Title = "Выбор документа"; Width = 616; Height = 588; MinWidth = 606; MinHeight = 574;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; AutomationProperties.SetAutomationId(this, "Found.DocumentPicker.Window");
        var root = new Grid { Background = SystemColors.ControlBrush }; Content = root;
        int lines = summary.Count(x => x == '\n') + 1;
        root.RowDefinitions.Add(new() { Height = new GridLength(Math.Max(38, lines * 15 + 20)) });
        root.RowDefinitions.Add(new() { Height = new GridLength(184), MinHeight = 70 });
        root.RowDefinitions.Add(new() { Height = new GridLength(1) });
        root.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 100 });
        root.RowDefinitions.Add(new() { Height = new GridLength(48) });
        var header = new Canvas(); root.Children.Add(header);
        var text = new TextBlock { Text = summary }; text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double summaryWidth = Math.Min(504, text.DesiredSize.Width + SystemParameters.VerticalScrollBarWidth);
        var scroll = new ScrollViewer { Content = text, Width = summaryWidth, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Height = Math.Max(18, lines * 15 + 4) };
        Canvas.SetLeft(scroll, 8); Canvas.SetTop(scroll, 8); header.Children.Add(scroll);
        AutomationProperties.SetAutomationId(scroll, "Found.DocumentPicker.Summary");
        var edit = new Button { Content = "Изменить", Width = 75, Height = 23 };
        Canvas.SetLeft(edit, summaryWidth + 16); Canvas.SetTop(edit, 8); header.Children.Add(edit);
        AutomationProperties.SetAutomationId(edit, "Found.DocumentPicker.Edit"); edit.Click += (_, _) => { Retry = true; Close(); };
        open = new Button { Content = "Открыть в новом окне", Width = 155, Height = 23 };
        Canvas.SetLeft(open, summaryWidth + 91 + SystemParameters.VerticalScrollBarWidth); Canvas.SetTop(open, 8); header.Children.Add(open);
        AutomationProperties.SetAutomationId(open, "Found.DocumentPicker.Open");
        open.ToolTip = openDocument is null ? "Отдельное окно документа относится к этапу B10." : null;
        open.Click += (_, _) => { if (openDocument is not null && controller.Details is { } card) { open.IsEnabled = false; externalTask = OpenAsync(card.DocumentId); } };

        documents = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow, CanUserAddRows = false, CanUserDeleteRows = false,
            CanUserSortColumns = false, HeadersVisibility = DataGridHeadersVisibility.Column, EnableRowVirtualization = true, EnableColumnVirtualization = true,
            Margin = new Thickness(6, 0, 6, 6) };
        Column("Код Документа", nameof(FoundDocument.DocumentId), 60); Column("Название документа", nameof(FoundDocument.Title), 75);
        Column("Дата Документа", nameof(FoundDocument.DocumentDate), 68, "dd.MM.yyyy"); Column("Номер Документа", nameof(FoundDocument.Number), 75);
        Column("Описание", nameof(FoundDocument.Description), 200);
        void Column(string title, string path, int width, string? format = null) => documents.Columns.Add(new DataGridTextColumn { Header = title,
            Binding = new Binding(path) { StringFormat = format }, Width = width });
        AutomationProperties.SetAutomationId(documents, "Found.DocumentPicker.Documents");
        var rowStyle = new Style(typeof(DataGridRow)); rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty,
            new Binding(nameof(FoundDocument.DocumentId)) { StringFormat = "Found.DocumentPicker.Document.{0}" })); documents.RowStyle = rowStyle;
        var documentGroup = new GroupBox { Header = "Документы", Content = documents }; Grid.SetRow(documentGroup, 1); root.Children.Add(documentGroup);
        var horizontal = new GridSplitter { Height = 1, HorizontalAlignment = HorizontalAlignment.Stretch,
            ResizeDirection = GridResizeDirection.Rows, ResizeBehavior = GridResizeBehavior.PreviousAndNext };
        Grid.SetRow(horizontal, 2); root.Children.Add(horizontal);
        var lower = new Grid(); lower.ColumnDefinitions.Add(new() { Width = new GridLength(296), MinWidth = 100 });
        lower.ColumnDefinitions.Add(new() { Width = new GridLength(3) }); lower.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star), MinWidth = 100 });
        Grid.SetRow(lower, 3); root.Children.Add(lower);
        var left = new Grid(); left.RowDefinitions.Add(new() { Height = new GridLength(152), MinHeight = 35 });
        left.RowDefinitions.Add(new() { Height = new GridLength(1) }); left.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star), MinHeight = 35 }); lower.Children.Add(left);
        people = new ListBox { DisplayMemberPath = nameof(LookupEntry.Caption), Margin = new Thickness(1, 0, 1, 1) }; TypeSelectionWindow.Virtualize(people);
        AutomationProperties.SetAutomationId(people, "Found.DocumentPicker.People"); left.Children.Add(new GroupBox { Header = "Лица", Content = people });
        var peopleSplitter = new GridSplitter { Height = 1, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Rows,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext }; Grid.SetRow(peopleSplitter, 1); left.Children.Add(peopleSplitter);
        links = new TreeView { Background = SystemColors.ControlLightBrush, BorderThickness = new Thickness(0) };
        AutomationProperties.SetAutomationId(links, "Found.DocumentPicker.Links"); var linkGroup = new GroupBox { Header = "Связи", Content = links };
        Grid.SetRow(linkGroup, 2); left.Children.Add(linkGroup); ConfigureLinks();
        var vertical = new GridSplitter { Width = 3, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext }; Grid.SetColumn(vertical, 1); lower.Children.Add(vertical);
        var viewer = new DockPanel(); Grid.SetColumn(viewer, 2); lower.Children.Add(viewer);
        DockPanel.SetDock(previewCaption, Dock.Top); viewer.Children.Add(previewCaption);
        var toolbar = new StackPanel { Orientation = Orientation.Horizontal, Height = 24 }; DockPanel.SetDock(toolbar, Dock.Top); viewer.Children.Add(toolbar);
        ViewAction("◀", "Previous", () => surface.Preview?.ChangePageAsync(-1) ?? Task.CompletedTask);
        ViewAction("▶", "Next", () => surface.Preview?.ChangePageAsync(1) ?? Task.CompletedTask);
        ViewAction("↻", "Rotate", () => surface.Preview?.RotateAsync() ?? Task.CompletedTask);
        void ViewAction(string caption, string id, Func<Task> action)
        { var button = new Button { Content = caption, Width = 30, Height = 23 }; AutomationProperties.SetAutomationId(button, "Found.DocumentPicker.Preview." + id);
            button.Click += async (_, _) => { if (!closing) await action(); }; toolbar.Children.Add(button); }
        DockPanel.SetDock(previewStatus, Dock.Bottom); viewer.Children.Add(previewStatus);
        viewer.Children.Add(new ScrollViewer { Content = image, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var footer = new Grid(); Grid.SetRow(footer, 4); root.Children.Add(footer);
        status.Margin = new Thickness(8, 5, 178, 0); status.VerticalAlignment = VerticalAlignment.Top; footer.Children.Add(status);
        AutomationProperties.SetAutomationId(status, "Found.DocumentPicker.Status");
        var actions = new Canvas { Width = 170, HorizontalAlignment = HorizontalAlignment.Right }; footer.Children.Add(actions);
        ok = new Button { Content = "OK", Width = 75, Height = 23, IsDefault = true }; Canvas.SetTop(ok, 13); actions.Children.Add(ok);
        var cancel = new Button { Content = "Отмена", Width = 75, Height = 23, IsCancel = true }; Canvas.SetLeft(cancel, 85); Canvas.SetTop(cancel, 13); actions.Children.Add(cancel);
        AutomationProperties.SetAutomationId(ok, "Found.DocumentPicker.OK"); AutomationProperties.SetAutomationId(cancel, "Found.DocumentPicker.Cancel");
        ok.Click += async (_, _) => await AcceptAsync(); cancel.Click += (_, _) => Close();
        documents.SelectionChanged += async (_, _) => { if (!closing && !rendering) await SelectAsync((documents.SelectedItem as FoundDocument)?.DocumentId); };
        documents.MouseDoubleClick += async (_, _) => { if (controller.CanAccept) await AcceptAsync(); };
        AttachPaging(documents, () => controller.Offset, () => controller.HasMore, offset => ChangePageAsync(offset));
        AttachPaging(people, () => surface.PeopleOffset, () => surface.HasMorePeople, surface.PeoplePageAsync);
        controller.PropertyChanged += Changed; surface.PropertyChanged += Changed;
        if (surface.Preview is { } preview) preview.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!controller.Loaded) await controller.LoadPageAsync(token: lifetime.Token); Update(); };
        Closed += (_, _) => completion.TrySetResult(); Update();
    }
    private void ConfigureLinks()
    {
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
        var menu = new ContextMenu(); links.ContextMenu = menu;
        menu.Opened += (_, _) =>
        {
            menu.Items.Clear(); if (surface.Links is not { } current || links.SelectedItem is not DocumentLinkPopupNode node || node.IsPlaceholder) return;
            Add("Предыдущие элементы", node.Offset > 0, Math.Max(0, node.Offset - 100)); Add("Следующие элементы", node.HasMore, node.Offset + 100);
            void Add(string title, bool enabled, int offset) { var item = new MenuItem { Header = title, IsEnabled = enabled };
                item.Click += async (_, _) => { if (!closing) await current.PageAsync(node, offset); }; menu.Items.Add(item); }
        };
    }
    private static void AttachPaging(Control control, Func<int> offset, Func<bool> more, Func<int, Task> load)
    {
        var menu = new ContextMenu(); control.ContextMenu = menu;
        menu.Opened += (_, _) => { menu.Items.Clear(); Add("Обновить", true, offset()); Add("Предыдущие элементы", offset() > 0, Math.Max(0, offset() - 100)); Add("Следующие элементы", more(), offset() + 100);
            void Add(string caption, bool enabled, int page) { var item = new MenuItem { Header = caption, IsEnabled = enabled }; item.Click += async (_, _) => await load(page); menu.Items.Add(item); } };
        control.PreviewKeyDown += async (_, args) => { if (Keyboard.Modifiers != ModifierKeys.Control) return;
            if (args.Key == Key.PageDown && more()) { args.Handled = true; await load(offset() + 100); }
            else if (args.Key == Key.PageUp && offset() > 0) { args.Handled = true; await load(Math.Max(0, offset() - 100)); } };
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
            if (!ReferenceEquals(rows, controller.Documents)) { rows = controller.Documents; documents.ItemsSource = rows; }
            documents.IsEnabled = !controller.IsBusy && !controller.IsAccepting; ok.IsEnabled = controller.CanAccept;
            open.IsEnabled = openDocument is not null && controller.CanAccept && externalTask.IsCompleted;
            people.ItemsSource = surface.People;
            if (!ReferenceEquals(observedLinks, surface.Links))
            { if (observedLinks is not null) observedLinks.PropertyChanged -= Changed; observedLinks = surface.Links; if (observedLinks is not null) observedLinks.PropertyChanged += Changed; links.ItemsSource = observedLinks?.Roots; }
            status.Text = controller.Status.Length > 0 ? controller.Status : surface.Status.Length > 0 ? surface.Status : surface.Links?.Status ?? ""; status.ToolTip = status.Text;
            previewCaption.Text = surface.PreviewCaption; previewCaption.ToolTip = surface.PreviewCaption;
            previewStatus.Text = surface.Preview?.Status ?? "Просмотр изображения недоступен на этом стенде.";
            var next = surface.Preview?.Frame;
            if (!ReferenceEquals(frame, next)) { frame = next; if (next is null) image.Source = null;
                else { var bitmap = BitmapSource.Create(next.Width, next.Height, 96, 96, PixelFormats.Bgra32, null, next.Pixels, next.Width * 4); bitmap.Freeze(); image.Source = bitmap; } }
        }
        finally { rendering = false; }
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; lifetime.Cancel(); controller.PropertyChanged -= Changed; surface.PropertyChanged -= Changed;
        if (observedLinks is not null) observedLinks.PropertyChanged -= Changed;
        if (surface.Preview is { } preview) preview.PropertyChanged -= Changed;
        await Task.WhenAll(controller.DisposeAsync().AsTask(), surface.DisposeAsync().AsTask(), externalTask); lifetime.Dispose();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
