using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Passive scanner chooser/capture view; device operations and owned page review remain in the model.</summary>
public sealed class ScannerWindow : OwnedFeatureWindow
{
    /// <summary>Creates a finite chooser; closing cancels and drains its isolated scan and review owner.</summary>
    public ScannerWindow(ScannerViewModel model, Func<ValueTask>? release = null) : base(model, "Сканирование", "B17.Scanner", release)
    {
        var panel = new StackPanel { Margin = new Thickness(12) };
        ComboBox Choice(string list, string selected, string id)
        {
            var choice = new ComboBox { DisplayMemberPath = "Name", Margin = new Thickness(4), MinWidth = 300 };
            AutomationProperties.SetAutomationId(choice, id);
            choice.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(list));
            choice.SetBinding(ComboBox.SelectedItemProperty, new Binding(selected) { Mode = BindingMode.TwoWay });
            return choice;
        }
        panel.Children.Add(FeatureUi.Row("Сканер", Choice(nameof(model.Devices), nameof(model.Device), "B17.ScannerDevice")));
        panel.Children.Add(FeatureUi.Button("Обновить", "B17.ScannerRefresh", model.RefreshAsync));
        panel.Children.Add(FeatureUi.Button("Параметры", "B17.ScannerItems", model.ReadItemsAsync));
        panel.Children.Add(FeatureUi.Row("Источник", Choice(nameof(model.Items), nameof(model.Item), "B17.ScannerItem")));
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
        panel.Children.Add(FeatureUi.Row("Режим", feed));
        panel.Children.Add(FeatureUi.Row("Максимум страниц", FeatureUi.Input(nameof(model.MaximumPages), "B17.ScannerPages")));
        panel.Children.Add(FeatureUi.Row("DPI по X", FeatureUi.Input(nameof(model.DpiX), "B17.ScannerDpiX")));
        panel.Children.Add(FeatureUi.Row("DPI по Y", FeatureUi.Input(nameof(model.DpiY), "B17.ScannerDpiY")));
        panel.Children.Add(FeatureUi.Button("Сканировать", "B17.ScannerStart", model.ScanAsync));
        panel.Children.Add(FeatureUi.Button("Отменить", "B17.ScannerCancel", () => { model.Cancel(); return Task.CompletedTask; }));
        panel.Children.Add(FeatureUi.Status("B17.ScannerStatus"));
        panel.Children.Add(FeatureUi.Button("Закрыть", "B17.ScannerClose", () => { Close(); return Task.CompletedTask; }));
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Loaded += async (_, _) => await model.RefreshAsync();
    }
}
