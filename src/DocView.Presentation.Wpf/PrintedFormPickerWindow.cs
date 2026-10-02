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

/// <summary>Source SelectPrintingFormDialog: top filter, two directory groups and bottom confirmation, 407×442 client.</summary>
/// <remarks>Owned by SearchPrintedFormsWindow. Reads, literal matching, type scope and selection are portable Core
/// responsibilities. This programmatic View virtualizes both lists and owns/drains its controller on close.</remarks>
internal sealed class PrintedFormPickerWindow : Window, IOwnedLookupWindow
{
    private readonly PrintedFormPickerController controller;
    private readonly ListBox types = new() { DisplayMemberPath = nameof(LookupEntry.Caption) };
    private readonly ListBox forms = new() { DisplayMemberPath = nameof(LookupEntry.Caption), SelectionMode = SelectionMode.Extended };
    private readonly TextBox filter = new() { MaxLength = 4000 };
    private readonly CheckBox inTypes = new() { Content = "в типах документов", IsChecked = true };
    private readonly CheckBox inForms = new() { Content = "в печатных формах", IsChecked = true };
    private readonly Button ok = new() { Content = "OK", IsDefault = true, Width = 75, Height = 23 };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
    private readonly TaskCompletionSource<IReadOnlyList<string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<string>? result;
    private IReadOnlyList<LookupEntry>? renderedTypes, renderedForms;
    private bool rendering, closing, allowClose;

    internal PrintedFormPickerWindow(PrintedFormPickerController controller)
    {
        this.controller = controller; Title = "Выбор печатной формы";
        Width = 423; Height = 481; MinWidth = 256; MinHeight = 279;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; LegacyDialogFrame.HideResizeButtons(this);
        AutomationProperties.SetAutomationId(this, "Found.PrintPicker.Window");
        var root = new DockPanel { Background = SystemColors.ControlBrush }; Content = root;
        var top = new Canvas { Height = 48 }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        void Top(FrameworkElement item, int x, int y, int width, int height, string id)
        { item.Width = width; item.Height = height; Canvas.SetLeft(item, x); Canvas.SetTop(item, y); AutomationProperties.SetAutomationId(item, id); top.Children.Add(item); }
        Top(new TextBlock { Text = "Фильтр:" }, 12, 9, 50, 13, "Found.PrintPicker.Label");
        Top(filter, 63, 6, 128, 20, "Found.PrintPicker.Filter");
        Top(inTypes, 63, 28, 132, 18, "Found.PrintPicker.InTypes");
        Top(inForms, 195, 28, 193, 18, "Found.PrintPicker.InForms");
        var footer = new Grid { Height = 34 }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); footer.ColumnDefinitions.Add(new() { Width = new GridLength(164) });
        footer.Children.Add(status); var actions = new Canvas(); Grid.SetColumn(actions, 1); footer.Children.Add(actions);
        Canvas.SetTop(ok, 6); actions.Children.Add(ok); AutomationProperties.SetAutomationId(ok, "Found.PrintPicker.OK");
        var cancel = new Button { Content = "Отмена", IsCancel = true, Width = 75, Height = 23 }; Canvas.SetLeft(cancel, 85); Canvas.SetTop(cancel, 6); actions.Children.Add(cancel);
        AutomationProperties.SetAutomationId(cancel, "Found.PrintPicker.Cancel");
        var body = new Grid(); root.Children.Add(body);
        body.ColumnDefinitions.Add(new() { Width = new GridLength(194, GridUnitType.Star), MinWidth = 70 });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(4) });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(209, GridUnitType.Star), MinWidth = 70 });
        var typeGroup = new GroupBox { Header = "Типы документов", Content = types, Padding = new Thickness(0) }; body.Children.Add(typeGroup);
        var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch }; Grid.SetColumn(splitter, 1); body.Children.Add(splitter);
        var formGroup = new GroupBox { Header = "Печатные формы", Content = forms, Padding = new Thickness(0) }; Grid.SetColumn(formGroup, 2); body.Children.Add(formGroup);
        ConfigureList(types, true); ConfigureList(forms, false);
        filter.TextChanged += async (_, _) => { if (IsLoaded && !closing) await FilterAsync(); };
        RoutedEventHandler scopeChanged = async (_, _) => { if (IsLoaded && !closing) await FilterAsync(); };
        inTypes.Checked += scopeChanged; inTypes.Unchecked += scopeChanged;
        inForms.Checked += scopeChanged; inForms.Unchecked += scopeChanged;
        types.SelectionChanged += async (_, _) =>
        { if (!rendering && !closing && types.SelectedItem is LookupEntry type) await controller.SelectTypeAsync(type); };
        forms.SelectionChanged += (_, _) =>
        { if (!rendering && !closing) controller.Select(forms.SelectedItems.Cast<LookupEntry>()); };
        ok.Click += (_, _) => { if (ok.IsEnabled) { result = controller.Accept(); Close(); } };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) await FilterAsync(); };
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    /// <summary>Keeps page navigation within the source lists; no substitute selection panel is introduced.</summary>
    private void ConfigureList(ListBox list, bool isTypes)
    {
        AutomationProperties.SetAutomationId(list, isTypes ? "Found.PrintPicker.Types" : "Found.PrintPicker.Forms");
        var rowStyle = new Style(typeof(ListBoxItem));
        rowStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LookupEntry.Caption))));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupEntry.Id))
            { StringFormat = isTypes ? "Found.PrintPicker.Type.{0}" : "Found.PrintPicker.Form.{0}" }));
        list.ItemContainerStyle = rowStyle;
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(list, true);
        var menu = new ContextMenu(); list.ContextMenu = menu;
        foreach (int direction in new[] { -1, 1 })
        { var item = new MenuItem { Header = direction < 0 ? "Предыдущая страница" : "Следующая страница" }; menu.Items.Add(item); item.Click += async (_, _) => { if (!closing) await controller.PageAsync(isTypes, direction); }; }
        list.PreviewKeyDown += async (_, args) =>
        { if (args.Key is not (Key.PageUp or Key.PageDown) || closing) return; args.Handled = true; await controller.PageAsync(isTypes, args.Key == Key.PageUp ? -1 : 1); };
    }
    private Task FilterAsync() => controller.FilterAsync(filter.Text, inTypes.IsChecked == true, inForms.IsChecked == true);
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (closing) return; rendering = true;
        try
        {
            if (!ReferenceEquals(renderedTypes, controller.Types)) { renderedTypes = controller.Types; types.ItemsSource = renderedTypes; }
            if (!ReferenceEquals(renderedForms, controller.Forms)) { renderedForms = controller.Forms; forms.ItemsSource = renderedForms; }
            types.SelectedItem = controller.TypeId is { } id ? controller.Types.FirstOrDefault(t => t.Id == id) : null;
            types.IsEnabled = !controller.TypesBusy; forms.IsEnabled = !controller.FormsBusy;
            ok.IsEnabled = !controller.FormsBusy && controller.Selected.Count > 0;
            status.Text = controller.Status; status.ToolTip = controller.Status;
        }
        finally { rendering = false; }
    }
    internal Task<IReadOnlyList<string>?> ChooseAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        await controller.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
