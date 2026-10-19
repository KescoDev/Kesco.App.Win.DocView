using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Пассивное собственное окно операции; закрывается только после завершения модели и необязательного исключительного владельца операции.</summary>
public abstract class OwnedFeatureWindow : Window
{
    private readonly OwnedFeatureViewModel model;
    private readonly Func<ValueTask>? release;
    private bool closing, allowClose;
    /// <summary>Создаёт ограниченное представление операции; при наличии исключительного освобождения сборка зависимостей передаёт владение.</summary>
    protected OwnedFeatureWindow(OwnedFeatureViewModel model, string title, string automationId, Func<ValueTask>? release)
    {
        this.model = model; this.release = release; DataContext = model; Title = title;
        Width = 900; Height = 650; MinWidth = 620; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, automationId);
    }
    /// <summary>Завершает отмену и удерживаемые ресурсы без блокировки Dispatcher; ошибка сохраняет владельца и окно.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        try
        {
            await model.DisposeAsync(); if (release is not null) await release();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch { closing = false; IsEnabled = true; Title = "Освобождение ресурсов не завершено. Повторите закрытие."; }
    }
}

/// <summary>Небольшие пассивные визуальные средства C#, общие для окон операций, без ввода-вывода и предметной логики.</summary>
internal static class FeatureUi
{
    internal static Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Margin = new Thickness(4), Padding = new Thickness(10, 4, 10, 4), MinWidth = 90 };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => { try { await action(); } catch { /* Модель отвечает за безопасные ошибки пользователя без исходного текста зависимостей. */ } };
        return button;
    }
    internal static TextBox Input(string property, string id, bool multiline = false)
    {
        var input = new TextBox { Margin = new Thickness(4), MinWidth = 150, AcceptsReturn = multiline, TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled };
        if (multiline) input.MinHeight = 100;
        AutomationProperties.SetAutomationId(input, id);
        input.SetBinding(TextBox.TextProperty, new Binding(property) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        return input;
    }
    internal static FrameworkElement Row(string label, FrameworkElement input)
    {
        var panel = new DockPanel(); var caption = new TextBlock { Text = label, Width = 130, Margin = new Thickness(4), VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(caption, Dock.Left); panel.Children.Add(caption); panel.Children.Add(input); return panel;
    }
    internal static TextBlock Status(string id)
    {
        var text = new TextBlock { Margin = new Thickness(8), TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(text, id); text.SetBinding(TextBlock.TextProperty, new Binding(nameof(OwnedFeatureViewModel.Status))); return text;
    }
    internal static DataGrid Grid(string id, params (string Caption, string Property)[] columns)
    {
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false, CanUserDeleteRows = false,
            EnableRowVirtualization = true, EnableColumnVirtualization = true, Margin = new Thickness(4), SelectionMode = DataGridSelectionMode.Single };
        AutomationProperties.SetAutomationId(grid, id);
        foreach (var column in columns) grid.Columns.Add(new DataGridTextColumn { Header = column.Caption, Binding = new Binding(column.Property), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        return grid;
    }
    internal static ComboBox Choice<T>(string property, string id) where T : struct, Enum
    {
        var choice = new ComboBox { ItemsSource = Enum.GetValues<T>(), Margin = new Thickness(4), MinWidth = 160 };
        AutomationProperties.SetAutomationId(choice, id); choice.SetBinding(ComboBox.SelectedItemProperty, new Binding(property) { Mode = BindingMode.TwoWay }); return choice;
    }
}
