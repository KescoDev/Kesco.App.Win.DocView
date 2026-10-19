using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходная компоновка поиска SelectTypeDialog: фильтр, именованные типы, прямые уточнения, похожие типы, признаки и OK/Cancel.</summary>
/// <remarks>Opened only by TypeSelectionWindow. Source search mode hides previous-form and incoming/outgoing panels.
/// Reads and state live in the portable controller; this C# View owns/drains it and exposes finite asynchronous close.</remarks>
internal sealed class DocumentTypePickerWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentTypePickerViewModel controller;
    private readonly TextBox filter;
    private readonly ListBox types, children, similar;
    private readonly CheckBox descendantsCheck, similarCheck;
    private readonly Button apply;
    private readonly TextBlock status;
    private readonly Dictionary<DocumentTypeLookupSection, (StackPanel Panel, Button Previous, Button Next)> paging = [];
    private readonly TaskCompletionSource<DocumentTypeLookupChoice?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private DocumentTypeLookupChoice? result;
    private bool changing, closing, allowClose;
    internal DocumentTypePickerWindow(DocumentTypePickerViewModel controller, bool showSearchOptions = true)
    {
        this.controller = controller; Title = "Выбор типа документа"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; Background = InterfaceBrushes.Control; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Lookup.TypePicker.Window");
        var layout = new Grid { Width = 538, Height = 471 }; layout.RowDefinitions.Add(new() { Height = new GridLength(40) }); layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) }); layout.RowDefinitions.Add(new() { Height = GridLength.Auto }); Content = layout;
        var filterPanel = new Grid(); layout.Children.Add(filterPanel); filterPanel.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Фильтр:", Margin = new Thickness(8, 10, 0, 0), VerticalAlignment = VerticalAlignment.Top }, TextBlock.TextProperty));
        filter = new TextBox { Height = 20, Width = 184, MaxLength = 300, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(64, 8, 0, 0) }; AutomationProperties.SetAutomationId(filter, "Lookup.TypePicker.Filter"); filterPanel.Children.Add(filter);
        DialogCaptions.Name(filter, "Фильтр типов документов");
        filter.TextChanged += async (_, _) => { if (!changing && !closing) await controller.SearchAsync(filter.Text); };
        var middle = new Grid(); Grid.SetRow(middle, 1); layout.Children.Add(middle); middle.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); middle.ColumnDefinitions.Add(new() { Width = new GridLength(3) }); middle.ColumnDefinitions.Add(new() { Width = new GridLength(288) });
        types = List("Lookup.TypePicker.Types", "Lookup.TypePicker.Type", DocumentTypeLookupSection.All); middle.Children.Add(Group("Типы документов", types, DocumentTypeLookupSection.All));
        var splitter = new GridSplitter { Width = 3, HorizontalAlignment = HorizontalAlignment.Stretch, ResizeDirection = GridResizeDirection.Columns, Background = InterfaceBrushes.Control }; DialogCaptions.Name(splitter, "Изменить размер панелей"); Grid.SetColumn(splitter, 1); middle.Children.Add(splitter);
        var related = new Grid(); Grid.SetColumn(related, 2); middle.Children.Add(related);
        foreach (var length in new[] { new GridLength(16), new GridLength(1, GridUnitType.Star), new GridLength(16), new GridLength(120) }) related.RowDefinitions.Add(new() { Height = length });
        descendantsCheck = DialogCaptions.Static(new CheckBox { Content = "Включая уточнения типа", Margin = new Thickness(8, 0, 0, 0) }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(descendantsCheck, "Lookup.Descendants"); related.Children.Add(descendantsCheck);
        children = List("Lookup.TypePicker.Children", "Lookup.TypePicker.Child", DocumentTypeLookupSection.Children); var childGroup = Group("Уточнения типа", children, DocumentTypeLookupSection.Children); Grid.SetRow(childGroup, 1); related.Children.Add(childGroup);
        similarCheck = DialogCaptions.Static(new CheckBox { Content = "Включая синонимы", Margin = new Thickness(8, 0, 0, 0) }, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(similarCheck, "Lookup.Similar"); Grid.SetRow(similarCheck, 2); related.Children.Add(similarCheck);
        similar = List("Lookup.TypePicker.Similar", "Lookup.TypePicker.Synonym", DocumentTypeLookupSection.Similar); var similarGroup = Group("Похожие типы", similar, DocumentTypeLookupSection.Similar); Grid.SetRow(similarGroup, 3); related.Children.Add(similarGroup);
        descendantsCheck.Checked += (_, _) => { if (!changing) controller.IncludeDescendants = true; }; descendantsCheck.Unchecked += (_, _) => { if (!changing) controller.IncludeDescendants = false; };
        similarCheck.Checked += (_, _) => { if (!changing) controller.IncludeSimilar = true; }; similarCheck.Unchecked += (_, _) => { if (!changing) controller.IncludeSimilar = false; };
        var footer = new Grid(); footer.RowDefinitions.Add(new() { Height = GridLength.Auto }); footer.RowDefinitions.Add(new() { Height = new GridLength(36) }); Grid.SetRow(footer, 2); layout.Children.Add(footer);
        status = new TextBlock { Margin = new Thickness(8, 2, 8, 2), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }; CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "Lookup.TypePicker.Status"); footer.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 3, 7) }; Grid.SetRow(buttons, 1); footer.Children.Add(buttons);
        apply = Action("OK", "Lookup.TypePicker.Apply", () => { result = controller.BuildChoice(); Close(); return Task.CompletedTask; }); apply.IsDefault = true; buttons.Children.Add(apply);
        var cancel = Action("Отмена", "Lookup.TypePicker.Cancel", () => { Close(); return Task.CompletedTask; }); cancel.IsCancel = true; cancel.Margin = new Thickness(10, 0, 0, 0); buttons.Children.Add(cancel);
        if (!showSearchOptions) descendantsCheck.Visibility = similarCheck.Visibility = Visibility.Collapsed;
        controller.PropertyChanged += Changed; Closed += (_, _) => completion.TrySetResult(result); Loaded += async (_, _) => await controller.SearchAsync(""); Update();
    }
    private ListBox List(string id, string rowPrefix, DocumentTypeLookupSection section)
    {
        var list = new ListBox { DisplayMemberPath = nameof(LookupEntry.Caption), BorderThickness = new Thickness(1) }; AutomationProperties.SetAutomationId(list, id); TypeSelectionWindow.Virtualize(list);
        var style = new Style(typeof(ListBoxItem)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupEntry.Id)) { StringFormat = rowPrefix + ".{0}" }));
        style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LookupEntry.Caption)))); CompletedDialogVisuals.FullCaption(style, nameof(LookupEntry.Caption)); list.ItemContainerStyle = style;
        list.SelectionChanged += async (_, _) => { if (!changing && !closing && list.SelectedItem is LookupEntry item) await controller.SelectAsync(item, section); };
        list.MouseDoubleClick += async (_, _) =>
        {
            if (changing || closing || list.SelectedItem is not LookupEntry item) return;
            if (section == DocumentTypeLookupSection.All)
            { var captured = controller.Selection; await controller.AwaitSelectionAsync(); if (!closing && controller.CanApply && controller.Selection == captured) { result = controller.BuildChoice(); Close(); } }
            else { changing = true; filter.Text = ""; changing = false; await controller.FocusTypeAsync(item, section); }
        };
        return list;
    }
    private GroupBox Group(string caption, ListBox list, DocumentTypeLookupSection section)
    {
        var group = new GroupBox { Header = caption, Padding = new Thickness(2) }; DesktopLanguagePresentation.Mark(group, GroupBox.HeaderProperty); var content = new DockPanel(); group.Content = content;
        var panel = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; DockPanel.SetDock(panel, Dock.Bottom); content.Children.Add(panel);
        var previous = PageButton("◀", -1, section); var next = PageButton("▶", 1, section); panel.Children.Add(previous); panel.Children.Add(next); paging.Add(section, (panel, previous, next)); content.Children.Add(list); return group;
    }
    private Button PageButton(string caption, int direction, DocumentTypeLookupSection section)
    {
        var button = new Button { Content = caption, Height = 16, MinWidth = 24, FontSize = 9 }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, "Lookup.TypePicker." + section + (direction < 0 ? ".Previous" : ".Next"));
        button.Click += async (_, _) => { if (!closing) { if (section == DocumentTypeLookupSection.All) await controller.PageAsync(direction); else await controller.RelatedPageAsync(section, direction); } }; return button;
    }
    private Button Action(string caption, string id, Func<Task> run)
    { var button = new Button { Content = caption, Width = 75, Height = 23 }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => { if (!closing) await run(); }; return button; }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        changing = true;
        try
        {
            if (!ReferenceEquals(types.ItemsSource, controller.Items)) types.ItemsSource = controller.Items;
            if (!ReferenceEquals(children.ItemsSource, controller.Children.Items)) children.ItemsSource = controller.Children.Items;
            if (!ReferenceEquals(similar.ItemsSource, controller.Similar.Items)) similar.ItemsSource = controller.Similar.Items;
            var selection = controller.Selection;
            types.SelectedItem = controller.Items.FirstOrDefault(x => x.Id == controller.ParentId);
            children.SelectedItem = selection is null ? null : controller.Children.Items.FirstOrDefault(x => x.Id == selection.Id);
            similar.SelectedItem = selection is null ? null : controller.Similar.Items.FirstOrDefault(x => x.Id == selection.Id);
            types.IsEnabled = !controller.IsDirectoryLoading && !closing; children.IsEnabled = similar.IsEnabled = !controller.IsBusy && !closing;
            descendantsCheck.IsChecked = controller.IncludeDescendants; similarCheck.IsChecked = controller.IncludeSimilar; apply.IsEnabled = !closing && controller.CanApply;
            descendantsCheck.IsEnabled = similarCheck.IsEnabled = !closing && !controller.IsBusy;
            foreach (var (section, (panel, previous, next)) in paging)
            {
                int offset = section switch { DocumentTypeLookupSection.All => controller.Offset, DocumentTypeLookupSection.Children => controller.ChildrenOffset, _ => controller.SimilarOffset };
                bool more = section switch { DocumentTypeLookupSection.All => controller.HasMore, DocumentTypeLookupSection.Children => controller.Children.HasMore, _ => controller.Similar.HasMore };
                panel.Visibility = offset > 0 || more ? Visibility.Visible : Visibility.Collapsed; previous.IsEnabled = !controller.IsBusy && offset > 0; next.IsEnabled = !controller.IsBusy && more;
            }
            status.Text = controller.Status.Contains("недоступен", StringComparison.Ordinal) || controller.Status.Contains("недоступен.", StringComparison.Ordinal) ? controller.Status : ""; filter.ToolTip = controller.Status;
        }
        finally { changing = false; }
    }
    /// <summary>Показывает собственный выбор; отделённый результат следует после фактического закрытия и завершения работы.</summary>
    internal Task<DocumentTypeLookupChoice?> PickAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    /// <summary>Отменяет и завершает чтения выбора; скрытое родительское окно выбранного списка может снова появиться только после Closed.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        try { await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }, System.Windows.Threading.DispatcherPriority.Background); }
    }
}
