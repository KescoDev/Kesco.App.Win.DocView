using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное представление разрешений владельца с сохранением списка сотрудников ShareWorkFolder, немедленных Add/Remove и флажка полного доступа.</summary>
/// <remarks>One portable controller owns every read/write. The View owns a modern local lookup child and drains it
/// before controller disposal. Close does not undo confirmed immediate writes. No SQL or grant rules live here.</remarks>
internal sealed class SharedFolderAccessWindow : Window, IOwnedLookupWindow
{
    private readonly SharedFolderCommandsViewModel controller;
    private readonly Func<string, LookupViewModel> lookup;
    private readonly DataGrid list = new() { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false, SelectionMode = DataGridSelectionMode.Extended, EnableRowVirtualization = true, EnableColumnVirtualization = true };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly CheckBox full = DialogCaptions.Static(new CheckBox(){ Content = "Полный доступ", IsThreeState = true, Margin = new Thickness(0, 8, 0, 4) }, ContentControl.ContentProperty);
    private readonly Button add, remove, refresh;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task active = Task.CompletedTask; private LookupWindow? child; private bool closing, allowClose, rendering, choosing;
    internal SharedFolderAccessWindow(SharedFolderCommandsViewModel controller, string caption, Func<string, LookupViewModel> lookup)
    {
        this.controller = controller; this.lookup = lookup; Title = $"Общий доступ к папке «{caption}»"; Width = 330; Height = 470; MinWidth = 330; MinHeight = 330; ShowInTaskbar = false; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "SharedAccess.Window"); var body = new DockPanel { Margin = new Thickness(3) }; Content = body;
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); body.Children.Add(footer);
        full.HorizontalAlignment = HorizontalAlignment.Center;
        AutomationProperties.SetAutomationId(full, "SharedAccess.FullAccess"); footer.Children.Add(full);
        // События состояния покрывают также Toggle автоматизации интерфейса, не вызывающий событие Click указателя.
        // Render подавляет эти события при восстановлении подтверждённого серверного снимка.
        full.Checked += AccessChanged; full.Unchecked += AccessChanged; full.Indeterminate += AccessChanged;
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "SharedAccess.Status"); footer.Children.Add(status);
        var commands = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 5) }; footer.Children.Add(commands);
        add = Button("Добавить…", "SharedAccess.Add", AddAsync); remove = Button("Удалить доступ", "SharedAccess.Remove", RemoveAsync); refresh = Button("Обновить", "SharedAccess.Refresh", controller.LoadAsync);
        foreach (var button in new[] { add, remove, refresh }) commands.Children.Add(button); commands.Children.Add(Button("Закрыть", "SharedAccess.Close", () => { Close(); return Task.CompletedTask; }));
        list.CanUserSortColumns = false; VirtualizingPanel.SetVirtualizationMode(list, VirtualizationMode.Recycling); VirtualizingPanel.SetCacheLength(list, new VirtualizationCacheLength(0)); ScrollViewer.SetCanContentScroll(list, true);
        var nameStyle = new Style(typeof(TextBlock)); CompletedDialogVisuals.FullCaption(nameStyle, nameof(SharedFolderGrant.RecipientName));
        nameStyle.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        nameStyle.Setters.Add(new Setter(TextBlock.MaxHeightProperty, 40d));
        nameStyle.Setters.Add(new Setter(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis));
        // Существующее подтверждённое имя остаётся в колонке; три компактные строки сохраняют
        // читаемость длинных разрешённых подписей без неограниченного роста строки.
        AutomationProperties.SetAutomationId(list, "SharedAccess.List"); list.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Сотрудник", Binding = new Binding(nameof(SharedFolderGrant.RecipientName)), ElementStyle = nameStyle, Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        list.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Доступ", Binding = new Binding(nameof(SharedFolderGrant.Access)) { Converter = new AccessCaption() }, Width = 104 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        var style = new Style(typeof(DataGridRow)); style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(SharedFolderGrant.RecipientId)) { StringFormat = "SharedAccess.Recipient.{0}" })); style.Setters.Add(new Setter(AutomationProperties.NameProperty, new Binding(nameof(SharedFolderGrant.RecipientName)))); list.RowStyle = style;
        body.Children.Add(DialogCaptions.Static(new GroupBox { Header = "Сотрудники", Content = list, Padding = new Thickness(0) }, System.Windows.Controls.HeaderedContentControl.HeaderProperty)); list.SelectionChanged += (_, _) => Render(); controller.PropertyChanged += Changed; Loaded += async (_, _) => { active = RunAsync(controller.LoadAsync); await active; }; Closed += (_, _) => completion.TrySetResult(); Render();
    }
    internal Task ShowAsync() { Show(); return completion.Task; }
    public Task CloseOwnedAsync() { if (!closing) Close(); return completion.Task; }
    private bool Writable => !closing && !choosing && !controller.IsBusy && !controller.IsUncertain && controller.Available;
    private SharedFolderGrant[] Selected() => list.SelectedItems.Cast<SharedFolderGrant>().ToArray();
    /// <summary>Фиксирует выбранные версии и желаемое право до возможного отображения заменяющего снимка при записи из очереди.</summary>
    private async void AccessChanged(object sender, RoutedEventArgs e)
    {
        if (rendering || !Writable) return;
        var selected = Selected(); if (selected.Length == 0) return;
        var access = full.IsChecked == true ? SharedFolderAccess.FullAccess : SharedFolderAccess.ReadOnly;
        active = RunAsync(() => controller.SetAccessAsync(selected, access)); await active;
    }
    private Button Button(string text, string id, Func<Task> action) { var button = new Button { Content = text, Padding = new Thickness(4, 2, 4, 2), MinHeight = 23, Margin = new Thickness(3, 0, 0, 3) }; DesktopLanguagePresentation.Mark(button, System.Windows.Controls.Button.ContentProperty); AutomationProperties.SetAutomationId(button, id); button.Click += async (_, _) => { if (!closing && !choosing && !controller.IsBusy) { active = RunAsync(action); await active; } }; return button; }
    private async Task AddAsync()
    {
        choosing = true; Render(); child = new LookupWindow(lookup("")) { Owner = this };
        try { var value = await child.PickAsync(); if (!closing && value is not null) await controller.AddRecipientSelectionAsync(value); }
        finally { await child.CloseOwnedAsync(); child = null; choosing = false; Render(); }
    }
    private async Task RemoveAsync()
    {
        var selection = Selected(); if (selection.Length == 0) return;
        var confirmation = new SearchDecisionWindow("Удалить выбранный общий доступ? Документы и расположения сохранятся.") { Owner = this, Title = "Общий доступ" };
        AutomationProperties.SetAutomationId(confirmation, "SharedAccess.ConfirmRemove");
        if (await confirmation.AskAsync())
            if (!closing) await controller.RemoveAsync(selection);
    }
    private async Task RunAsync(Func<Task> action) { try { await action(); } catch (Exception) { if (!closing) status.Text = "Действие не выполнено. Обновите данные."; } finally { Render(); } }
    private void Changed(object? sender, PropertyChangedEventArgs e) => Render();
    private void Render()
    {
        if (rendering) return;
        rendering = true; try
        {
            if (!ReferenceEquals(list.ItemsSource, controller.Grants)) { var selected = Selected().Select(x => x.RecipientId).ToHashSet(); list.ItemsSource = controller.Grants; foreach (var row in controller.Grants.Where(x => selected.Contains(x.RecipientId))) list.SelectedItems.Add(row); }
            var rows = Selected();
            full.IsChecked = rows.Length == 0 ? false : rows.All(x => x.Access == SharedFolderAccess.FullAccess) ? true : rows.All(x => x.Access == SharedFolderAccess.ReadOnly) ? false : null;
            full.IsEnabled = remove.IsEnabled = Writable && rows.Length is > 0 and <= 100; add.IsEnabled = Writable; refresh.IsEnabled = !closing && !choosing && !controller.IsBusy; status.Text = controller.Status;
        }
        finally { rendering = false; }
    }
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return; closing = true; IsEnabled = false; controller.CancelCurrent();
        try { if (child is not null) await child.CloseOwnedAsync(); foreach (var window in OwnedWindows.Cast<Window>().ToArray()) { if (window is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else window.Close(); } await active; await controller.DisposeAsync(); controller.PropertyChanged -= Changed; }
        finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
    private sealed class AccessCaption : IValueConverter
    { public object Convert(object value, Type target, object parameter, CultureInfo culture) => value is SharedFolderAccess.FullAccess ? "Полный доступ" : "Только чтение"; public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => throw new NotSupportedException(); }
}
