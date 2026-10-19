using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Неисполняющее представление выбора сканера; операции устройства и управляемый просмотр страниц остаются в модели.</summary>
public sealed class ScannerWindow : OwnedFeatureWindow
{
    /// <summary>Создаёт ограниченный диалог выбора; закрытие отменяет и завершает изолированное сканирование и владельца просмотра.</summary>
    public ScannerWindow(ScannerViewModel model, Func<ValueTask>? release = null) : base(model, "Сканирование", "B17.Scanner", release)
    {
        LegacyParityVisuals.Dialog(this);
        var layout = new Grid { Margin = new Thickness(8) };
        layout.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new() { Height = GridLength.Auto });
        var panel = new StackPanel { Margin = new Thickness(12) };
        layout.Children.Add(FeatureVisuals.Settings(panel));
        ComboBox Choice(string list, string selected, string id)
        {
            var choice = new ComboBox { DisplayMemberPath = "Name", Margin = new Thickness(4), MinWidth = 300 };
            AutomationProperties.SetAutomationId(choice, id);
            choice.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(list));
            choice.SetBinding(ComboBox.SelectedItemProperty, new Binding(selected) { Mode = BindingMode.TwoWay });
            return choice;
        }
        panel.Children.Add(FeatureVisuals.AccessibleRow("Сканер", Choice(nameof(model.Devices), nameof(model.Device), "B17.ScannerDevice")));
        panel.Children.Add(FeatureVisuals.Button("Обновить", "B17.ScannerRefresh", model.RefreshAsync));
        panel.Children.Add(FeatureVisuals.Button("Параметры", "B17.ScannerItems", model.ReadItemsAsync));
        panel.Children.Add(FeatureVisuals.AccessibleRow("Источник", Choice(nameof(model.Items), nameof(model.Item), "B17.ScannerItem")));
        var feed = new ComboBox
        {
            ItemsSource = new Dictionary<ScannerFeedMode, string>
            {
                [ScannerFeedMode.Default] = "Настройки сканера",
                [ScannerFeedMode.Flatbed] = "Планшет",
                [ScannerFeedMode.Feeder] = "Автоподатчик",
                [ScannerFeedMode.DuplexFrontFirst] = "Две стороны, лицевая первой"
            },
            DisplayMemberPath = "Value",
            SelectedValuePath = "Key",
            Margin = new Thickness(4)
        };
        AutomationProperties.SetAutomationId(feed, "B17.ScannerFeed");
        feed.SetBinding(ComboBox.SelectedValueProperty, new Binding(nameof(model.Feed)) { Mode = BindingMode.TwoWay });
        panel.Children.Add(FeatureVisuals.AccessibleRow("Режим", feed));
        panel.Children.Add(FeatureVisuals.AccessibleRow("Максимум страниц", FeatureUi.Input(nameof(model.MaximumPages), "B17.ScannerPages")));
        panel.Children.Add(FeatureVisuals.AccessibleRow("DPI по X", FeatureUi.Input(nameof(model.DpiX), "B17.ScannerDpiX")));
        panel.Children.Add(FeatureVisuals.AccessibleRow("DPI по Y", FeatureUi.Input(nameof(model.DpiY), "B17.ScannerDpiY")));
        var commands = new WrapPanel();
        commands.Children.Add(FeatureVisuals.Button("Сканировать", "B17.ScannerStart", model.ScanAsync));
        commands.Children.Add(FeatureVisuals.Button("Отменить", "B17.ScannerCancel", () => { model.Cancel(); return Task.CompletedTask; }));
        commands.Children.Add(FeatureVisuals.Button("Закрыть", "B17.ScannerClose", () => { Close(); return Task.CompletedTask; }));
        Grid.SetRow(commands, 2); layout.Children.Add(commands);
        var status = FeatureUi.Status("B17.ScannerStatus");
        Grid.SetRow(status, 1); layout.Children.Add(status);
        Content = layout;
        Loaded += async (_, _) => await model.RefreshAsync();
    }
}
