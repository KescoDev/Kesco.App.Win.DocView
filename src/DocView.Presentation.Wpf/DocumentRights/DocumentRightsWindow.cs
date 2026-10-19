using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Замена DocUserListDialog только для чтения: столбцы сотрудника и работы, исходное назначение и явное закрытие.</summary>
/// <remarks>Owns its portable page ViewModel. Lists virtualize; navigation requests only one hundred-row page.
/// Closing drains the read before completion. No grant/recipient mutations or directory names in operational logs.</remarks>
internal sealed class DocumentRightsWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentRightsViewModel viewModel;
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool closing, allowClose;
    internal DocumentRightsWindow(DocumentRightsViewModel viewModel)
    {
        this.viewModel = viewModel; DataContext = viewModel; Title = $"Права на документ ({viewModel.DocumentId})";
        Width = 340; Height = 330; MinWidth = 320; MinHeight = 260; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "Properties.Rights.Window");
        var panel = new DockPanel { Margin = new Thickness(10) }; Content = panel;
        var caption = DialogCaptions.Static(new TextBlock { Text = "Сотрудники, имеющие права на этот документ", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty); DockPanel.SetDock(caption, Dock.Top); panel.Children.Add(caption);
        var actions = new Grid { Margin = new Thickness(0, 8, 0, 0) };
        actions.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        actions.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        actions.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        var previous = new Button { Content = "←", Width = 28, Height = 26, HorizontalAlignment = HorizontalAlignment.Left }; previous.SetBinding(Button.CommandProperty, new Binding(nameof(viewModel.LoadCommand)));
        CommandIcons.Toolbar(previous, "Properties.Rights.Previous", "Предыдущая страница прав");
        previous.SetBinding(Button.CommandParameterProperty, new Binding(nameof(viewModel.Offset)) { Converter = new Offset(-100) }); AutomationProperties.SetAutomationId(previous, "Properties.Rights.Previous"); actions.Children.Add(previous);
        var next = new Button { Content = "→", Width = 28, Height = 26, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(32, 0, 0, 0) }; next.SetBinding(Button.CommandProperty, new Binding(nameof(viewModel.LoadCommand)));
        CommandIcons.Toolbar(next, "Properties.Rights.Next", "Следующая страница прав");
        next.SetBinding(Button.CommandParameterProperty, new Binding(nameof(viewModel.Offset)) { Converter = new Offset(100) }); next.SetBinding(IsEnabledProperty, new Binding("Page.HasMore")); AutomationProperties.SetAutomationId(next, "Properties.Rights.Next"); actions.Children.Add(next);
        DialogCaptions.Name(previous, "Предыдущая страница сотрудников с правами");
        DialogCaptions.Name(next, "Следующая страница сотрудников с правами");
        var close = new Button { Content = "OK", Width = 85, Height = 26, IsDefault = true, IsCancel = true }; Grid.SetColumn(close, 1); AutomationProperties.SetAutomationId(close, "Properties.Rights.Close"); close.Click += (_, _) => Close(); actions.Children.Add(close);
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }; status.SetBinding(TextBlock.TextProperty, new Binding(nameof(viewModel.Status))); DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        var grid = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, HeadersVisibility = DataGridHeadersVisibility.Column };
        AutomationProperties.SetAutomationId(grid, "Properties.Rights.Employees"); TypeSelectionWindow.Virtualize(grid);
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Сотрудник", Binding = new Binding(nameof(DocumentRightEmployee.Caption)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "В работе", Binding = new Binding(nameof(DocumentRightEmployee.InWork)) { Converter = new YesNo() }, Width = 85 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("Page.Items")); panel.Children.Add(grid);
        Loaded += async (_, _) => await viewModel.LoadCommand.ExecuteAsync(); Closed += (_, _) => completion.TrySetResult();
    }
    /// <summary>Показывает собственный список и завершается после окончания чтения и фактического закрытия.</summary>
    internal Task ShowOwnedAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync() { if (!closing) Close(); await completion.Task; }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        // Даже уже завершённое ожидание должно выйти из текущего события Closing до окончательного Close.
        try { await viewModel.DisposeAsync(); } finally { await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
    }
    private sealed class Offset(int delta) : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => Math.Max(0, checked((int)value + delta));
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
    private sealed class YesNo : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? "Да" : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
