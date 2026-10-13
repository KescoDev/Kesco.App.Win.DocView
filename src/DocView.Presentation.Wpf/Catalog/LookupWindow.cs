using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Modeless owned catalog picker with a detached draft; no field changes before explicit Apply.</summary>
/// <remarks>Opened by search/catalog workflows. Loads names lazily, virtualizes both lists and owns/drains
/// its portable controller on close. Cancellable asynchronous completion replaces modal synchronization.</remarks>
internal sealed class LookupWindow : Window, IOwnedLookupWindow
{
    /// <summary>Shows this already owned dialog and completes only after its detached draft and controller lifetime close.</summary>
    internal async Task<string?> PickAsync() { Show(); await shutdown.Completion; return result; }
    private readonly LookupViewModel controller;
    private readonly DataGrid available;
    private readonly ListBox selected;
    private readonly TextBox search;
    private readonly TextBlock status;
    private readonly Button previous, next, choose, remove, apply;
    private readonly StackPanel flags;
    private bool closing;
    private readonly SearchWindowShutdown shutdown;
    private Task initial = Task.CompletedTask;
    private string? result;
    internal LookupWindow(LookupViewModel controller)
    {
        LegacyParityVisuals.Dialog(this);
        ExperimentalVisualTheme.Install(this);
        shutdown = new(CleanupAsync, action => Dispatcher.BeginInvoke(action), Close);
        this.controller = controller; Title = "Выбор из справочника — " + controller.Kind; Width = 720; Height = 620; MinWidth = 500; MinHeight = 450; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Lookup.Window");
        var layout = new DockPanel { Margin = new Thickness(12) }; Content = layout;
        var filter = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; DockPanel.SetDock(filter, Dock.Top); layout.Children.Add(filter);
        search = new TextBox { MaxLength = 300, Padding = new Thickness(4) }; AutomationProperties.SetAutomationId(search, "Lookup.Text");
        DialogCaptions.Name(search, "Поиск в справочнике");
        var find = Button("Найти", "Lookup.Search", () => controller.SearchAsync(search.Text)); DockPanel.SetDock(find, Dock.Right); filter.Children.Add(find); filter.Children.Add(search);
        search.KeyDown += async (_, e) => { if (!closing && e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; await controller.SearchAsync(search.Text); } };
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; AutomationProperties.SetAutomationId(status, "Lookup.Status"); footer.Children.Add(status);
        var actions = new WrapPanel(); footer.Children.Add(actions);
        previous = Button("Назад", "Lookup.Previous", () => controller.PageAsync(-1)); next = Button("Далее", "Lookup.Next", () => controller.PageAsync(1)); actions.Children.Add(previous); actions.Children.Add(next);
        apply = Button("Применить", "Lookup.Apply", () =>
        { try { result = controller.BuildValue(); Close(); } catch (ArgumentException error) { status.Text = error.Message; } return Task.CompletedTask; }); actions.Children.Add(apply);
        actions.Children.Add(Button("Отмена", "Lookup.Cancel", () => { Close(); return Task.CompletedTask; }));
        var split = new Grid(); split.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); split.ColumnDefinitions.Add(new() { Width = new GridLength(260) }); layout.Children.Add(split);
        available = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, EnableColumnVirtualization = true };
        ScrollViewer.SetCanContentScroll(available, true); VirtualizingPanel.SetVirtualizationMode(available, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(available, new VirtualizationCacheLength(0));
        AutomationProperties.SetAutomationId(available, "Lookup.Available");
        available.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Код", Binding = new Binding(nameof(LookupEntry.Id)), Width = DataGridLength.Auto }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        available.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Название", Binding = new Binding(nameof(LookupEntry.Caption)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        var style = new Style(typeof(DataGridRow)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupEntry.Id)) { StringFormat = "Lookup.Item.{0}" })); available.RowStyle = style;
        available.SelectionChanged += (_, _) => Update(); available.MouseDoubleClick += (_, _) => Choose(); split.Children.Add(available);
        var draft = new DockPanel { Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(draft, 1); split.Children.Add(draft);
        draft.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Выбранные значения", FontWeight = FontWeights.SemiBold }, TextBlock.TextProperty)); DockPanel.SetDock(draft.Children[^1], Dock.Top);
        var draftActions = new WrapPanel { Margin = new Thickness(0, 6, 0, 6) }; DockPanel.SetDock(draftActions, Dock.Bottom); draft.Children.Add(draftActions);
        selected = new ListBox { ItemsSource = controller.Selected, DisplayMemberPath = nameof(LookupSelection.Caption) }; AutomationProperties.SetAutomationId(selected, "Lookup.Selected");
        choose = Button("Выбрать", "Lookup.Choose", () => { Choose(); return Task.CompletedTask; }); remove = Button("Убрать", "Lookup.Remove", () => { if (selected.SelectedItem is LookupSelection item) controller.Remove(item); return Task.CompletedTask; });
        draftActions.Children.Add(choose); draftActions.Children.Add(remove); draftActions.Children.Add(Button("Очистить", "Lookup.Clear", () => { controller.Clear(); return Task.CompletedTask; }));
        flags = new StackPanel(); DockPanel.SetDock(flags, Dock.Bottom); draft.Children.Add(flags);
        VirtualizingPanel.SetIsVirtualizing(selected, true); VirtualizingPanel.SetVirtualizationMode(selected, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(selected, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(selected, true);
        selected.SelectionChanged += (_, _) => { BuildFlags(); Update(); }; draft.Children.Add(selected);
        controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { search.Focus(); initial = controller.SearchAsync(""); await initial; };
        Closed += (_, _) => shutdown.NotifyClosed(); Update();
    }
    /// <summary>Opens an owned asynchronous dialog; the task completes only after its pending catalog load drains.</summary>
    internal static Task<string?> PickAsync(Window owner, LookupViewModel controller)
    {
        if (controller.Kind == LookupKind.DocumentType && controller.Format == LookupValueFormat.Types) return new TypeSelectionWindow(controller) { Owner = owner }.PickAsync();
        return new LookupWindow(controller) { Owner = owner }.PickAsync();
    }
    /// <summary>Lets the owning View await picker shutdown before releasing shared application services.</summary>
    internal Task CloseOwnedAsync() { if (!closing) Close(); return shutdown.Completion; }
    Task IOwnedLookupWindow.CloseOwnedAsync() => CloseOwnedAsync();
    private Button Button(string caption, string id, Func<Task> action)
    { var button = new Button { Content = caption, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 5, 0) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => { if (!closing) await action(); }; return button; }
    private void Choose() { if (!closing && !controller.IsBusy && available.SelectedItem is LookupEntry item) controller.Add(item); }
    private void BuildFlags()
    {
        flags.Children.Clear(); if (controller.Format != LookupValueFormat.Types || selected.SelectedItem is not LookupSelection item) return;
        foreach (var (caption, property, id) in new[] { ("С подтипами", nameof(item.Descendants), "Lookup.Descendants"), ("С похожими типами", nameof(item.Similar), "Lookup.Similar") })
        { var check = new CheckBox { Content = caption, DataContext = item, Margin = new Thickness(0, 4, 0, 4) }; DesktopLanguagePresentation.Mark(check, CheckBox.ContentProperty); check.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(property) { Mode = BindingMode.TwoWay }); AutomationProperties.SetAutomationId(check, id); flags.Children.Add(check); }
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Update();
    private void Update()
    {
        if (closing) return;
        available.ItemsSource = controller.Items; available.IsEnabled = !controller.IsBusy;
        status.Text = controller.IsBusy ? "Загрузка справочника…" : controller.Items.Count == 0 && controller.Status.StartsWith("Справочник загружен", StringComparison.Ordinal) ? "Значения не найдены. Измените запрос." : controller.Status;
        previous.IsEnabled = !controller.IsBusy && controller.Offset > 0; next.IsEnabled = !controller.IsBusy && controller.HasMore; choose.IsEnabled = !controller.IsBusy && available.SelectedItem is LookupEntry; remove.IsEnabled = selected.SelectedItem is LookupSelection; apply.IsEnabled = !closing;
    }
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (!e.Cancel) e.Cancel = !shutdown.RequestClose();
    }
    private async Task CleanupAsync()
    {
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        await Task.WhenAll(controller.DisposeAsync().AsTask(), initial);
    }
}
