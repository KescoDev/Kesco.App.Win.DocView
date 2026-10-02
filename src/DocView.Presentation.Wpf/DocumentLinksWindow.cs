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

/// <summary>Source-shaped borderless MenuList popup below the Links toolbar button, with Show in catalog at the bottom.</summary>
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
    private readonly Func<int, Task>? openDocument;
    internal DocumentLinksWindow(DocumentLinkPopupViewModel controller, FrameworkElement anchor, Func<int, Task>? openDocument = null)
    {
        this.controller = controller; this.openDocument = openDocument; Title = "Связи документа"; Width = 296; Height = 200; FontSize = 11;
        WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.Manual;
        AutomationProperties.SetAutomationId(this, "Links.Window");
        var point = anchor.PointToScreen(new Point(0, anchor.ActualHeight));
        var transform = PresentationSource.FromVisual(anchor)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        point = transform.Transform(point); var area = SystemParameters.WorkArea;
        Left = Math.Max(area.Left, Math.Min(point.X, area.Right - Width)); Top = point.Y + 3 + Height <= area.Bottom ? point.Y + 3 : Math.Max(area.Top, point.Y - anchor.ActualHeight - Height);
        var panel = new DockPanel(); Content = new Border { BorderBrush = SystemColors.ControlDarkBrush, BorderThickness = new Thickness(1), Child = panel };
        add = new Button { Content = "Показать в каталоге", Height = 23, Margin = new Thickness(0) };
        AutomationProperties.SetAutomationId(add, "Pinned.Add"); DockPanel.SetDock(add, Dock.Bottom); panel.Children.Add(add);
        add.Click += (_, _) => { if (controller.Initialized && !controller.IsBusy) { result = true; Close(); } };
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) }; AutomationProperties.SetAutomationId(status, "Links.Status");
        DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        tree = new TreeView { BorderThickness = new Thickness(0), Background = SystemColors.ControlLightBrush, ContextMenu = menu };
        AutomationProperties.SetAutomationId(tree, "Links.Tree"); panel.Children.Add(tree);
        var style = new Style(typeof(TreeViewItem));
        style.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(nameof(DocumentLinkPopupNode.Caption))));
        style.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(DocumentLinkPopupNode.Children))));
        style.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(DocumentLinkPopupNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentLinkPopupNode.AutomationId))));
        style.Setters.Add(new Setter(ForegroundProperty, Brushes.Violet));
        var results = new DataTrigger { Binding = new Binding(nameof(DocumentLinkPopupNode.Direction)), Value = CatalogLinkDirection.Results };
        results.Setters.Add(new Setter(ForegroundProperty, Brushes.RoyalBlue)); style.Triggers.Add(results); tree.Resources[typeof(TreeViewItem)] = style;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(tree, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(tree, true);
        tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(async (_, args) =>
        { if (!closing && args.OriginalSource is TreeViewItem { DataContext: DocumentLinkPopupNode node } && !node.IsPlaceholder) await controller.ExpandAsync(node); }));
        tree.MouseDoubleClick += async (_, _) => await OpenSelectedAsync();
        tree.PreviewKeyDown += async (_, args) => { if (args.Key == Key.Enter) { args.Handled = true; await OpenSelectedAsync(); } };
        tree.ContextMenuOpening += (_, args) =>
        {
            menu.Items.Clear(); if (closing || controller.IsBusy || tree.SelectedItem is not DocumentLinkPopupNode node || node.IsPlaceholder) { args.Handled = true; return; }
            void Item(string caption, string id, Func<Task> action, bool enabled = true)
            { var item = new MenuItem { Header = caption, IsEnabled = enabled }; AutomationProperties.SetAutomationId(item, id); item.Click += async (_, _) => await action(); menu.Items.Add(item); }
            if (node.Item?.DocumentId is not null) Item("Открыть в новом окне", "Links.OpenDocument", OpenSelectedAsync, openDocument is not null);
            if (node.Offset > 0) Item("Предыдущие элементы", "Links.Previous", () => controller.PageAsync(node, Math.Max(0, node.Offset - 100)));
            if (node.HasMore) Item("Следующие элементы", "Links.Next", () => controller.PageAsync(node, checked(node.Offset + 100)));
            if (menu.Items.Count == 0) args.Handled = true;
        };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Deactivated += async (_, _) => await Dispatcher.InvokeAsync(() => { if (!closing && !menu.IsOpen) Close(); }, System.Windows.Threading.DispatcherPriority.Background);
        menu.Closed += async (_, _) => await Dispatcher.InvokeAsync(() => { if (!closing && !IsActive) Close(); }, System.Windows.Threading.DispatcherPriority.Background);
        controller.PropertyChanged += Changed; Loaded += async (_, _) => await controller.LoadAsync();
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    /// <summary>Shows the owned popup; true means only an explicit Show in catalog choice after actual closure.</summary>
    internal Task<bool> PickAsync() { Show(); return completion.Task; }
    /// <summary>Owner shutdown awaits controller cancellation/drain and actual Closed completion.</summary>
    internal async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    /// <summary>Invokes only the supplied separate-content workflow for an authorized loaded leaf, then dismisses the popup.</summary>
    private async Task OpenSelectedAsync()
    {
        if (closing || controller.IsBusy || openDocument is null || tree.SelectedItem is not DocumentLinkPopupNode { Item.DocumentId: { } id }) return;
        await openDocument(id); Close();
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    /// <summary>Projects bounded read state into the existing virtualized tree and bottom action; it never loads a new branch.</summary>
    private void Update()
    {
        tree.ItemsSource = controller.Roots; status.Text = controller.Status; status.Visibility = status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        add.IsEnabled = !closing && controller.Initialized && !controller.IsBusy; tree.IsEnabled = !closing;
    }
    /// <summary>The view never abandons decoder/database-independent popup reads on deactivation or owner close.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
