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

/// <summary>Исходный SelectPrintingFormDialog: верхний фильтр, две группы справочника и нижнее подтверждение, клиентская область 407×442.</summary>
/// <remarks>Owned by SearchPrintedFormsWindow. Reads, literal matching, type scope and selection are portable Core
/// responsibilities. This programmatic View virtualizes both lists and owns/drains its controller on close.</remarks>
internal sealed class PrintedFormPickerWindow : Window, IOwnedLookupWindow
{
    private readonly PrintedFormPickerViewModel controller;
    private readonly ListBox types = new() { DisplayMemberPath = nameof(LookupEntry.Caption) };
    private readonly ListBox forms = new() { DisplayMemberPath = nameof(LookupEntry.Caption), SelectionMode = SelectionMode.Extended };
    private readonly TextBox filter = new() { MaxLength = 4000 };
    private readonly CheckBox inTypes = DialogCaptions.Static(new CheckBox(){ Content = "в типах документов", IsChecked = true }, ContentControl.ContentProperty);
    private readonly CheckBox inForms = DialogCaptions.Static(new CheckBox(){ Content = "в печатных формах", IsChecked = true }, ContentControl.ContentProperty);
    private readonly Button ok = new() { Content = "OK", IsDefault = true, Width = 75, Height = 23 };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 2, 8, 2) };
    private readonly TaskCompletionSource<IReadOnlyList<string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyList<string>? result;
    private IReadOnlyList<LookupEntry>? renderedTypes, renderedForms;
    private bool rendering, closing, allowClose;

    internal PrintedFormPickerWindow(PrintedFormPickerViewModel controller)
    {
        this.controller = controller; Title = "Выбор печатной формы"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         Width = 423; Height = 481; MinWidth = 256; MinHeight = 279;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11; LegacyDialogFrame.HideResizeButtons(this);
        AutomationProperties.SetAutomationId(this, "Found.PrintPicker.Window");
        var root = new DockPanel { Background = InterfaceBrushes.Control }; Content = root;
        var top = new Grid { Margin = new Thickness(12, 6, 12, 2) }; DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
        top.RowDefinitions.Add(new() { Height = new GridLength(20) }); top.RowDefinitions.Add(new() { Height = GridLength.Auto });
        top.ColumnDefinitions.Add(new() { Width = new GridLength(51) }); top.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        var label = DialogCaptions.Static(new TextBlock { Text = "Фильтр:", VerticalAlignment = VerticalAlignment.Center }, TextBlock.TextProperty);
        AutomationProperties.SetAutomationId(label, "Found.PrintPicker.Label"); top.Children.Add(label);
        filter.Width = 128; filter.HorizontalAlignment = HorizontalAlignment.Left; Grid.SetColumn(filter, 1);
        AutomationProperties.SetAutomationId(filter, "Found.PrintPicker.Filter"); top.Children.Add(filter);
        AutomationProperties.SetLabeledBy(filter, label);
        DialogCaptions.Name(filter, "Фильтр печатных форм и типов документов");
        var scopes = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) }; Grid.SetRow(scopes, 1); Grid.SetColumn(scopes, 1); top.Children.Add(scopes);
        inTypes.Margin = new Thickness(0, 0, 8, 2); inForms.Margin = new Thickness(0, 0, 0, 2);
        AutomationProperties.SetAutomationId(inTypes, "Found.PrintPicker.InTypes"); AutomationProperties.SetAutomationId(inForms, "Found.PrintPicker.InForms");
        scopes.Children.Add(inTypes); scopes.Children.Add(inForms);
        var footer = new Grid { Height = 60 }; DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        footer.RowDefinitions.Add(new() { Height = new GridLength(28) }); footer.RowDefinitions.Add(new() { Height = new GridLength(32) });
        footer.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) }); footer.ColumnDefinitions.Add(new() { Width = new GridLength(164) });
        Grid.SetColumnSpan(status, 2); footer.Children.Add(status); var actions = new Canvas(); Grid.SetColumn(actions, 1); Grid.SetRow(actions, 1); footer.Children.Add(actions);
        Canvas.SetTop(ok, 6); actions.Children.Add(ok); AutomationProperties.SetAutomationId(ok, "Found.PrintPicker.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true, Width = 75, Height = 23 }, ContentControl.ContentProperty); Canvas.SetLeft(cancel, 85); Canvas.SetTop(cancel, 6); actions.Children.Add(cancel);
        AutomationProperties.SetAutomationId(cancel, "Found.PrintPicker.Cancel");
        var body = new Grid(); root.Children.Add(body);
        body.ColumnDefinitions.Add(new() { Width = new GridLength(194, GridUnitType.Star), MinWidth = 70 });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(4) });
        body.ColumnDefinitions.Add(new() { Width = new GridLength(209, GridUnitType.Star), MinWidth = 70 });
        var typeGroup = DialogCaptions.Static(new GroupBox { Header = "Типы документов", Content = types, Padding = new Thickness(0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty); body.Children.Add(typeGroup);
        var splitter = new GridSplitter { Width = 4, HorizontalAlignment = HorizontalAlignment.Stretch }; DialogCaptions.Name(splitter, "Изменить размер панелей"); Grid.SetColumn(splitter, 1); body.Children.Add(splitter);
        var formGroup = DialogCaptions.Static(new GroupBox { Header = "Печатные формы", Content = forms, Padding = new Thickness(0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty); Grid.SetColumn(formGroup, 2); body.Children.Add(formGroup);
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
    /// <summary>Сохраняет навигацию страниц внутри исходных списков; заменяющую панель выбора не добавляет.</summary>
    private void ConfigureList(ListBox list, bool isTypes)
    {
        AutomationProperties.SetAutomationId(list, isTypes ? "Found.PrintPicker.Types" : "Found.PrintPicker.Forms");
        var rowStyle = new Style(typeof(ListBoxItem));
        rowStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LookupEntry.Caption))));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupEntry.Id))
        { StringFormat = isTypes ? "Found.PrintPicker.Type.{0}" : "Found.PrintPicker.Form.{0}" }));
        CompletedDialogVisuals.FullCaption(rowStyle, nameof(LookupEntry.Caption)); list.ItemContainerStyle = rowStyle;
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); ScrollViewer.SetCanContentScroll(list, true);
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize }; list.ContextMenu = menu;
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
