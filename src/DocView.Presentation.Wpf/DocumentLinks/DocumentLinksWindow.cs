using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный всплывающий MenuList без рамки под кнопкой связей с действием показа в каталоге снизу.</summary>
/// <remarks>Owns only its detached read controller; pin writes occur after actual closure in the main workspace.
/// Field/type children load on expansion, direction roots are direct and never recurse through documents.
/// Esc, deactivation and owner shutdown cancel/drain reads before completing. Separate document opening is a
/// B10 capability, supplied independently; missing capability must not be redirected to a work dialog.</remarks>
internal sealed class DocumentLinksWindow : Window
{
    private readonly DocumentLinkPopupViewModel controller;
    private readonly TreeView tree;
    private readonly Button add;
    private readonly TextBlock status;
    private readonly ContextMenu menu = new();
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool result, closing, allowClose;
    internal bool ShowInCatalogRequested => result;
    private readonly Func<int, Task>? openDocument;
    private readonly DocumentLinksViewModel? editor;
    private readonly Action<int>? publish;
    private readonly Button? create;
    private readonly CancellationTokenSource lifetime = new();
    private Task mutation = Task.CompletedTask;
    private bool holding;
    private readonly IncrementalGrid59 incremental;
    internal Func<int, string?>? HttpLink60 { get; }
    internal Func<int, IReadOnlyList<DocumentOpenTarget60>>? ExistingWindows60 { get; }
    internal DocumentLinksWindow(DocumentLinkPopupViewModel controller, FrameworkElement anchor, Func<int, Task>? openDocument = null,
        Func<Window, DocumentLinksViewModel>? editorFactory = null, Action<int>? publish = null, bool startCreate = false,
        Func<int, string?>? httpLink = null, Func<int, IReadOnlyList<DocumentOpenTarget60>>? existingWindows = null)
    {
        HttpLink60 = httpLink; ExistingWindows60 = existingWindows;
        this.controller = controller; this.openDocument = openDocument; Title = "Связи документа"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 296; Height = 200; FontSize = 11;
        LegacyParityVisuals.Dialog(this);
        this.publish = publish; editor = editorFactory?.Invoke(this);
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.Manual;
        AutomationProperties.SetAutomationId(this, "Links.Window");
        var point = anchor.PointToScreen(new Point(0, anchor.ActualHeight));
        var transform = PresentationSource.FromVisual(anchor)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        point = transform.Transform(point); var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, Math.Min(point.X, area.Right - Width)); Top = point.Y + 3 + Height <= area.Bottom ? point.Y + 3 : Math.Max(area.Top, point.Y - anchor.ActualHeight - Height);
        var panel = new DockPanel(); Content = new Border { BorderBrush = InterfaceBrushes.ControlDark, BorderThickness = new Thickness(1), Child = panel };
        add = DialogCaptions.Static(new Button { Content = "Показать в каталоге", Height = 23, Margin = new Thickness(0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(add, "Pinned.Add"); DockPanel.SetDock(add, Dock.Bottom); panel.Children.Add(add);
        add.Click += (_, _) => { if (controller.Initialized && !controller.IsBusy) { result = true; Close(); } };
        if (editor is not null)
        {
            create = DialogCaptions.Static(new Button { Content = "Создать связь…", Height = 23 }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(create, "Links.Create");
            // View владеет задачей процесса вместе с командой: деактивация его формой выбора не должна закрывать всплывающее окно.
            create.Click += async (_, _) => await RunMutationAsync(() => editor.CreateCommand.ExecuteAsync());
            DockPanel.SetDock(create, Dock.Bottom); panel.Children.Add(create); editor.PropertyChanged += Changed; editor.CreateCommand.CanExecuteChanged += CommandAvailability;
        }
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) }; AutomationProperties.SetAutomationId(status, "Links.Status");
        DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        tree = new TreeView { BorderThickness = new Thickness(0), Background = InterfaceBrushes.ControlLight, ContextMenu = menu };
        AutomationProperties.SetAutomationId(tree, "Links.Tree"); panel.Children.Add(tree);
        incremental = new(tree, () => !closing && !holding && !controller.IsBusy && controller.IncrementalTarget is not null,
            () => controller.LoadedNodeCount,controller.LoadMoreAsync,_ => { });
        DialogCaptions.Name(tree, "Связи документа");
        var style = new Style(typeof(TreeViewItem));
        style.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(nameof(DocumentLinkPopupNode.Caption))));
        // Стандартный TreeViewItem измеряет столбец Auto заголовка с бесконечной шириной.
        // Ограничиваем существующую переносимую подпись в этом всплывающем окне фиксированной ширины; сохраняем прокрутку глубоких уровней.
        var caption = LegacyParityVisuals.WrappedCaption();
        caption.VisualTree.SetValue(TextBlock.MaxWidthProperty, 230d);
        style.Setters.Add(new Setter(HeaderedItemsControl.HeaderTemplateProperty, caption));
        style.Setters.Add(new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
        style.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(DocumentLinkPopupNode.Children))));
        style.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(DocumentLinkPopupNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentLinkPopupNode.AutomationId))));
        style.Setters.Add(new Setter(ForegroundProperty, Brushes.Violet));
        var results = new DataTrigger { Binding = new Binding(nameof(DocumentLinkPopupNode.Direction)), Value = CatalogLinkDirection.Results };
        results.Setters.Add(new Setter(ForegroundProperty, Brushes.RoyalBlue)); style.Triggers.Add(results); tree.Resources[typeof(TreeViewItem)] = style;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(tree, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(tree, true);
        ScrollViewer.SetHorizontalScrollBarVisibility(tree, ScrollBarVisibility.Auto);
        tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(async (_, args) =>
        { if (!closing && args.OriginalSource is TreeViewItem { DataContext: DocumentLinkPopupNode node } && !node.IsPlaceholder) await controller.ExpandAsync(node); }));
        tree.MouseDoubleClick += async (_, _) => await OpenSelectedAsync();
        tree.PreviewKeyDown += async (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; await OpenSelectedAsync(); } };
        tree.ContextMenuOpening += (_, args) =>
        {
            menu.Items.Clear(); if (closing || holding || controller.IsBusy || tree.SelectedItem is not DocumentLinkPopupNode node || node.IsPlaceholder) { args.Handled = true; return; }
            bool Current() => !closing && !holding && !controller.IsBusy && ReferenceEquals(tree.SelectedItem, node);
            void Item(string caption, string id, Func<Task> action, bool enabled = true)
            { var item = new MenuItem { Header = caption, IsEnabled = enabled }; AutomationProperties.SetAutomationId(item, id); item.Click += async (_, _) => { if (Current()) await action(); }; menu.Items.Add(item); }
            if (node.Item?.DocumentId is { } capturedId) Item("Открыть в новом окне", "Links.OpenDocument", async () => { if (openDocument is not null) { await openDocument(capturedId); Close(); } }, openDocument is not null);
            if (editor is not null && controller.SelectionFor(node) is { } selected)
            {
                Item("Удалить связь…", "Links.Delete", () => RunMutationAsync(async () =>
                { await editor.SelectCommand.ExecuteAsync(selected); lifetime.Token.ThrowIfCancellationRequested(); await editor.DeleteCommand.ExecuteAsync(); }));
                foreach (int delta in new[] { -1, 1 })
                {
                    var neighbor = controller.NeighborFor(node, delta);
                    Item(delta < 0 ? "Выше" : "Ниже", delta < 0 ? "Links.MoveUp" : "Links.MoveDown", () => RunMutationAsync(async () =>
                    { await editor.SelectCommand.ExecuteAsync(selected); lifetime.Token.ThrowIfCancellationRequested(); await editor.SwapCommand.ExecuteAsync(neighbor); }), neighbor is not null);
                }
            }
            if (controller.IncrementalTarget is not null) Item("Повторить дозагрузку", "Links.Next", () => { incremental.Retry(); return Task.CompletedTask; });
            if (node.Item?.DocumentId is { } clipboardId) LinkedDocumentMenu60.Complete(menu, clipboardId, node.Caption, Current,
                HttpLink60?.Invoke(clipboardId), ExistingWindows60?.Invoke(clipboardId).Select(target => (target.Caption, target.IsAvailable, target.OpenAsync)).ToArray(),
                error => { status.Text = error.Message; status.Visibility = Visibility.Visible; });
            if (menu.Items.Count == 0) args.Handled = true;
        };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Deactivated += async (_, _) => await Dispatcher.InvokeAsync(() => { if (!closing && !holding && !menu.IsOpen) Close(); }, System.Windows.Threading.DispatcherPriority.Background);
        menu.Closed += async (_, _) => await Dispatcher.InvokeAsync(() => { if (!closing && !holding && !IsActive) Close(); }, System.Windows.Threading.DispatcherPriority.Background);
        controller.PropertyChanged += Changed; Loaded += async (_, _) => { await controller.LoadAsync(); if (!closing && startCreate && editor is not null) await RunMutationAsync(() => editor.CreateCommand.ExecuteAsync()); };
        Closed += (_, _) => { incremental.Dispose(); completion.TrySetResult(result); }; Update();
    }
    /// <summary>Показывает собственное всплывающее окно; true означает только явный выбор показа в каталоге после фактического закрытия.</summary>
    internal Task<bool> PickAsync() { Show(); return completion.Task; }
    /// <summary>Завершение владельца ожидает отмену и завершение контроллера и фактическое Closed.</summary>
    internal async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    /// <summary>Вызывает только переданную отдельную операцию содержимого разрешённого загруженного листа, затем закрывает всплывающее окно.</summary>
    private async Task OpenSelectedAsync()
    {
        if (closing || controller.IsBusy || openDocument is null || tree.SelectedItem is not DocumentLinkPopupNode { Item.DocumentId: { } id }) return;
        await openDocument(id); Close();
    }
    private Task RunMutationAsync(Func<Task> action)
    {
        if (closing || holding || controller.IsBusy || editor is null) return mutation;
        holding = true; mutation = RunMutationCoreAsync(action); return mutation;
    }
    private async Task RunMutationCoreAsync(Func<Task> action)
    {
        try
        {
            Update(); await action(); lifetime.Token.ThrowIfCancellationRequested();
            if (editor!.NeedsRefresh) { publish?.Invoke(controller.DocumentId); await controller.LoadAsync(); }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally { holding = false; if (!closing) { Activate(); Update(); } }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void CommandAvailability(object? sender, EventArgs args) { if (!closing) Update(); }
    /// <summary>Показывает ограниченное состояние чтения в существующем виртуализированном дереве и нижнем действии; новые ветви не загружает.</summary>
    private void Update()
    {
        tree.ItemsSource = controller.Roots; status.Text = editor?.Status is { Length: > 0 } message ? message : controller.Status; status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        incremental.Update(controller.Roots);
        add.IsEnabled = !closing && !holding && controller.Initialized && !controller.IsBusy; tree.IsEnabled = !closing && !holding;
        if (create is not null) create.IsEnabled = !closing && !holding && !controller.IsBusy && editor!.CreateCommand.CanExecute(null);
    }
    /// <summary>Представление не оставляет бесхозные чтения всплывающего окна при деактивации и закрытии владельца.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        lifetime.Cancel();
        try
        {
            if (editor is not null) { await editor.DisposeAsync(); editor.PropertyChanged -= Changed; editor.CreateCommand.CanExecuteChanged -= CommandAvailability; }
            await controller.DisposeAsync(); await mutation; controller.PropertyChanged -= Changed; lifetime.Dispose();
        }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
