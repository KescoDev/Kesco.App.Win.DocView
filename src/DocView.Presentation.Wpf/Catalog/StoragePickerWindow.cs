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

/// <summary>Исходный SelectArchiveDialog с постоянной клиентской областью 292×273, деревом и нижними OK/Cancel.</summary>
/// <remarks>Owns a lazy Core controller; the source's full-load DTree is replaced by a virtualized WPF tree.
/// Parent and leaf nodes are selectable, double-click confirms. Page actions live in the tree context menu.
/// Close cancels/drains reads and completes only after actual window closure.</remarks>
internal sealed class StoragePickerWindow : Window, IOwnedLookupWindow
{
    private readonly StoragePickerViewModel controller;
    private readonly TreeView tree = new();
    private readonly Button ok = new() { Content = "OK", IsDefault = true };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap };
    private readonly TaskCompletionSource<StorageDirectoryEntry?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private StorageDirectoryEntry? result;
    private bool closing, allowClose;

    internal StoragePickerWindow(StoragePickerViewModel controller, int? initialId)
    {
        this.controller = controller; Title = "Выбор хранилища"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.StoragePicker.Window");
        var panel = new Canvas { Width = 292, Height = 273, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement item, int x, int y, int w, int h, string id)
        { item.Width = w; item.Height = h; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); panel.Children.Add(item); }
        Put(tree, 0, 0, 292, 207, "Found.StoragePicker.Tree");
        DialogCaptions.Name(tree, "Хранилища");
        Put(status, 2, 209, 288, 28, "Found.StoragePicker.Status");
        Put(ok, 120, 243, 75, 23, "Found.StoragePicker.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, 205, 243, 75, 23, "Found.StoragePicker.Cancel");
        var template = new HierarchicalDataTemplate(typeof(StoragePickerNode)) { ItemsSource = new Binding(nameof(StoragePickerNode.Children)) };
        var caption = new FrameworkElementFactory(typeof(TextBlock)); caption.SetBinding(TextBlock.TextProperty, new Binding(nameof(StoragePickerNode.Caption))); template.VisualTree = caption;
        tree.ItemTemplate = template;
        var style = new Style(typeof(TreeViewItem));
        style.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(StoragePickerNode.IsExpanded)) { Mode = BindingMode.TwoWay }));
        style.Setters.Add(new Setter(TreeViewItem.IsSelectedProperty, new Binding(nameof(StoragePickerNode.IsSelected)) { Mode = BindingMode.TwoWay }));
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(StoragePickerNode.Caption))));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding("Entry.Id") { StringFormat = "Found.StoragePicker.Node.{0}" }));
        tree.ItemContainerStyle = style; tree.ItemsSource = controller.Root.Children;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(tree, true);
        tree.AddHandler(TreeViewItem.ExpandedEvent, new RoutedEventHandler(async (_, args) =>
        { if (!closing && args.OriginalSource is TreeViewItem { DataContext: StoragePickerNode node }) await controller.ExpandAsync(node); }));
        tree.SelectedItemChanged += (_, args) => { if (!closing) controller.Select(args.NewValue as StoragePickerNode); };
        tree.MouseDoubleClick += (_, args) =>
        { if (!closing && ok.IsEnabled && args.OriginalSource is DependencyObject target && FindItem(target) is { DataContext: StoragePickerNode node } && ReferenceEquals(node, controller.Selected)) { args.Handled = true; Accept(); } };
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize }; tree.ContextMenu = menu;
        PageAction("Предыдущая страница этого уровня", -1, false); PageAction("Следующая страница этого уровня", 1, false);
        menu.Items.Add(new Separator()); PageAction("Предыдущая страница корней", -1, true); PageAction("Следующая страница корней", 1, true);
        void PageAction(string text, int direction, bool roots)
        { var item = new MenuItem { Header = text }; menu.Items.Add(item); item.Click += async (_, _) => { if (!closing) await controller.PageAsync(roots ? controller.Root : controller.Selected?.Parent ?? controller.Root, direction); }; }
        ok.Click += (_, _) => Accept(); cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) await controller.InitializeAsync(initialId); };
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    private static TreeViewItem? FindItem(DependencyObject target)
    { while (target is not TreeViewItem) { if (target is not Visual) return null; target = VisualTreeHelper.GetParent(target); if (target is null) return null; } return (TreeViewItem)target; }
    private void Accept() { if (!closing && ok.IsEnabled) { result = controller.Accept(); Close(); } }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    { if (closing) return; ok.IsEnabled = !controller.IsBusy && controller.Selected?.Entry is not null; status.Text = controller.Status; status.ToolTip = controller.Status; }
    internal Task<StorageDirectoryEntry?> ChooseAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        await controller.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
