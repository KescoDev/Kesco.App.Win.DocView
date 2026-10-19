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

/// <summary>Исходные редакторы единственного списка Бухгалтерии/ТипыФинопераций с исходной клиентской геометрией.</summary>
/// <remarks>Owns a detached lookup controller and its bounded, cancellable reads. Page replacement restores
/// visible identity without committing selection; unavailable original values survive OK unchanged (DIV-043).
/// Context-menu and page keys request bounded pages without adding an alternative search/selection panel.
/// Parent awaits actual closure, including controller disposal; only OK returns a value patch.</remarks>
internal sealed class SearchSingleCatalogWindow : Window, IOwnedLookupWindow
{
    private readonly LookupViewModel controller;
    private readonly ListBox list = new() { DisplayMemberPath = nameof(LookupEntry.Caption) };
    private readonly TextBlock status = new() { TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.Wrap };
    private readonly Button ok = new() { Content = "OK", IsDefault = true };
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    private IReadOnlyList<LookupEntry>? rendered;
    private bool rendering, closing, allowClose;

    internal SearchSingleCatalogWindow(LookupViewModel controller)
    {
        if (controller.Multiple || controller.Kind is not (LookupKind.Accounting or LookupKind.FinancialType))
            throw new ArgumentException("Expected a single accounting or financial-type lookup.", nameof(controller));
        this.controller = controller;
        bool accounting = controller.Kind == LookupKind.Accounting;
        int width = accounting ? 290 : 370;
        Title = accounting ? "Бухгалтерии" : "Типы финопераций";
        SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.SingleCatalog.Window");
        var panel = new Canvas { Width = width, Height = 176, Background = InterfaceBrushes.Control }; Content = panel;
        void Put(FrameworkElement control, int x, int y, int w, int h, string id)
        { control.Width = w; control.Height = h; Canvas.SetLeft(control, x); Canvas.SetTop(control, y); AutomationProperties.SetAutomationId(control, id); panel.Children.Add(control); }
        Put(list, 8, 8, accounting ? 270 : 358, 104, "Found.SingleCatalog.Items");
        var rowStyle = new Style(typeof(ListBoxItem));
        rowStyle.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(LookupEntry.Caption))));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(LookupEntry.Id)) { StringFormat = "Found.SingleCatalog.Item.{0}" }));
        CompletedDialogVisuals.FullCaption(rowStyle, nameof(LookupEntry.Caption)); list.ItemContainerStyle = rowStyle;
        VirtualizingPanel.SetIsVirtualizing(list, true); VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(list, true);
        Put(status, 8, 114, width - 16, 26, "Found.SingleCatalog.Status");
        Put(ok, width - 160, 144, 75, 23, "Found.SingleCatalog.OK");
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true }, ContentControl.ContentProperty); Put(cancel, width - 80, 144, 75, 23, "Found.SingleCatalog.Cancel");
        var menu = new ContextMenu { FontFamily = FontFamily, FontSize = FontSize }; list.ContextMenu = menu;
        AddPage("Предыдущая страница", -1); AddPage("Следующая страница", 1);
        var refresh = DialogCaptions.Static(new MenuItem { Header = "Обновить" }, System.Windows.Controls.HeaderedItemsControl.HeaderProperty); menu.Items.Add(refresh);
        refresh.Click += async (_, _) => { if (!closing && !controller.IsBusy) await controller.SearchAsync(""); };
        void AddPage(string caption, int direction)
        { var item = new MenuItem { Header = caption }; DesktopLanguagePresentation.Mark(item, MenuItem.HeaderProperty); menu.Items.Add(item); item.Click += async (_, _) => await PageAsync(direction); }
        list.PreviewKeyDown += async (_, args) =>
        {
            if (args.Key is not (Key.PageUp or Key.PageDown)) return;
            args.Handled = true; await PageAsync(args.Key == Key.PageUp ? -1 : 1);
        };
        list.SelectionChanged += (_, _) =>
        { if (!rendering && !closing && !controller.IsBusy && list.SelectedItem is LookupEntry item) controller.Add(item); };
        ok.Click += (_, _) =>
        {
            if (controller.IsBusy) return;
            try { result = new Dictionary<string, string> { ["value"] = controller.BuildValue() }; Close(); }
            catch (ArgumentException error) { status.Text = error.Message; status.ToolTip = error.Message; }
        };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { if (!closing) await controller.SearchAsync(""); };
        Closed += (_, _) => completion.TrySetResult(result); Update();
    }
    private Task PageAsync(int direction) => closing || controller.IsBusy ? Task.CompletedTask : controller.PageAsync(direction);
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        if (closing) return;
        if (!ReferenceEquals(rendered, controller.Items))
        {
            rendering = true;
            try
            {
                rendered = controller.Items; list.ItemsSource = rendered;
                int? selected = controller.Selected.Count == 1 ? controller.Selected[0].Id : null;
                list.SelectedItem = selected is null ? null : rendered.FirstOrDefault(x => x.Id == selected);
            }
            finally { rendering = false; }
        }
        list.IsEnabled = ok.IsEnabled = !controller.IsBusy;
        status.Text = controller.Status; status.ToolTip = controller.Status;
    }
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    /// <summary>Отменяет незавершённые чтения страниц до завершения сеанса редактора владельца.</summary>
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; controller.PropertyChanged -= Changed;
        await controller.DisposeAsync();
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
