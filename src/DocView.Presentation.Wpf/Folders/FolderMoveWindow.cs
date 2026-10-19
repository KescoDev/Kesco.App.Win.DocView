using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивная немодальная альтернатива перетаскиванию папки с доступными клавиатуре назначением и выбором помещения внутрь либо перед папкой.</summary>
/// <remarks>MainWindow owns the view; FolderMoveViewModel owns captured state, validation, writes and cancellation.</remarks>
internal sealed class FolderMoveWindow : Window
{
    private readonly FolderMoveViewModel controller;
    private readonly ListBox targets;
    private readonly RadioButton before;
    private readonly Button confirm;
    private readonly TextBlock status;
    private bool closing, allowClose;

    /// <summary>Создаёт зафиксированное название источника, виртуализированный список назначений, выбор размещения и наблюдаемый статус операции.</summary>
    internal FolderMoveWindow(FolderMoveViewModel controller)
    {
        this.controller = controller;
        Title = "Переместить папку";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 600; Height = 470; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "FolderMove.Window");
        var layout = new DockPanel { Margin = new Thickness(8) };
        var caption = new TextBlock { Text = $"Переместить «{controller.Name}»:", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 12) };
        DialogCaptions.Format(caption, "Переместить «{0}»:", controller.Name);
        CompletedDialogVisuals.BoundedText(caption); AutomationProperties.SetAutomationId(caption, "FolderMove.Source"); DockPanel.SetDock(caption, Dock.Top); layout.Children.Add(caption);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 6) };
        var into = DialogCaptions.Static(new RadioButton { Content = "В выбранную папку", IsChecked = true, Margin = new Thickness(0, 0, 20, 0) }, ContentControl.ContentProperty);
        before = DialogCaptions.Static(new RadioButton { Content = "Перед выбранной папкой" }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(into, "FolderMove.Into"); AutomationProperties.SetAutomationId(before, "FolderMove.Before");
        modes.Children.Add(into); modes.Children.Add(before); footer.Children.Add(modes);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = InterfaceBrushes.DarkRed, Margin = new Thickness(0, 0, 0, 8) };
        CompletedDialogVisuals.BoundedText(status); AutomationProperties.SetAutomationId(status, "FolderMove.Status"); footer.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        confirm = DialogCaptions.Static(new Button { Content = "Переместить", IsDefault = true, MinWidth = 96, Height = 23, Padding = new Thickness(5, 1, 5, 1), IsEnabled = false }, ContentControl.ContentProperty);
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true, MinWidth = 75, Height = 23, Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(8, 0, 0, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(confirm, "FolderMove.Confirm"); AutomationProperties.SetAutomationId(cancel, "FolderMove.Cancel");
        buttons.Children.Add(confirm); buttons.Children.Add(cancel); footer.Children.Add(buttons);
        targets = new ListBox { ItemsSource = controller.Destinations, DisplayMemberPath = nameof(FolderDestination.Caption) };
        AutomationProperties.SetAutomationId(targets, "FolderMove.Targets");
        var itemStyle = new Style(typeof(ListBoxItem));
        itemStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FolderDestination.AutomationId))));
        CompletedDialogVisuals.FullCaption(itemStyle, nameof(FolderDestination.Caption)); targets.ItemContainerStyle = itemStyle;
        VirtualizingPanel.SetIsVirtualizing(targets, true); VirtualizingPanel.SetVirtualizationMode(targets, VirtualizationMode.Recycling);
        layout.Children.Add(targets); Content = layout;
        targets.SelectionChanged += (_, _) => UpdateState(); into.Checked += (_, _) => UpdateState(); before.Checked += (_, _) => UpdateState();
        confirm.Click += async (_, _) =>
        {
            if (targets.SelectedItem is not FolderDestination destination) return;
            await controller.ConfirmAsync(destination.Key, Kind);
            if (!closing && controller.IsComplete) Close();
        };
        cancel.Click += (_, _) => Close(); controller.PropertyChanged += Changed;
    }
    private FolderMoveKind Kind => before.IsChecked == true ? FolderMoveKind.Before : FolderMoveKind.Into;
    private void Changed(object? sender, PropertyChangedEventArgs args) => UpdateState();
    private void UpdateState()
    {
        confirm.IsEnabled = !closing && targets.SelectedItem is FolderDestination target && controller.CanMoveTo(target.Key, Kind);
        targets.IsEnabled = !closing && !controller.IsBusy && !controller.RequiresRefresh;
        status.Text = controller.IsBusy ? "Перемещение…" : controller.Error;
    }
    /// <summary>Отменяет контроллер и дожидается его до снятия подписок представления; окончательное закрытие ставит в очередь против повторного входа.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return;
        e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
