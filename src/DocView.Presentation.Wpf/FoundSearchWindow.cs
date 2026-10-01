using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>First search slice: explicit ID criteria and the three legacy operations on persisted found documents.</summary>
/// <remarks>MainWindow owns this modeless View. The controller owns all validation, writes, paging and cancellation.
/// Closing drains the controller. This slice does not yet replace the full legacy XML criterion editor.</remarks>
internal sealed class FoundSearchWindow : Window
{
    private readonly FoundSearchController controller;
    private readonly TextBox codes;
    private readonly DataGrid results;
    private readonly TextBlock status;
    private readonly Button replace, intersect, add, refresh, previous, next, cancel;
    private bool closing, allowClose;
    internal FoundSearchWindow(FoundSearchController controller)
    {
        this.controller = controller;
        Title = "Поиск по кодам — Найденные"; Width = 900; Height = 620; MinWidth = 700; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Found.Window");
        var layout = new DockPanel { Margin = new Thickness(12) };
        var criteria = new StackPanel(); DockPanel.SetDock(criteria, Dock.Top); layout.Children.Add(criteria);
        criteria.Children.Add(new TextBlock { Text = "Коды документов через запятую", Margin = new Thickness(0, 0, 0, 4) });
        codes = new TextBox { MaxLength = 110000, Padding = new Thickness(4) }; AutomationProperties.SetAutomationId(codes, "Found.Codes"); criteria.Children.Add(codes);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) }; criteria.Children.Add(actions);
        replace = Button("Новый поиск", "Replace", () => controller.SearchAsync(codes.Text, FoundSearchMode.Replace));
        intersect = Button("Искать в найденных", "Intersect", () => controller.SearchAsync(codes.Text, FoundSearchMode.Intersect));
        add = Button("Добавить к найденным", "Add", () => controller.SearchAsync(codes.Text, FoundSearchMode.Add));
        actions.Children.Add(replace); actions.Children.Add(intersect); actions.Children.Add(add);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; AutomationProperties.SetAutomationId(status, "Found.Status"); footer.Children.Add(status);
        var navigation = new WrapPanel(); footer.Children.Add(navigation);
        refresh = Button("Обновить", "Refresh", controller.RefreshAsync);
        previous = Button("Назад", "Previous", () => controller.ChangePageAsync(-1));
        next = Button("Далее", "Next", () => controller.ChangePageAsync(1));
        cancel = Button("Отмена операции", "Cancel", () => { controller.Cancel(); return Task.CompletedTask; });
        foreach (var button in new[] { refresh, previous, next, cancel }) navigation.Children.Add(button);
        navigation.Children.Add(Button("Закрыть", "Close", () => { Close(); return Task.CompletedTask; }));
        results = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, SelectionMode = DataGridSelectionMode.Single };
        AutomationProperties.SetAutomationId(results, "Found.Results");
        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FoundDocument.DocumentId)) { StringFormat = "Found.Document.{0}" }));
        results.RowStyle = rowStyle;
        foreach (var (header, property) in new[] { ("Код", nameof(FoundDocument.DocumentId)), ("Название", nameof(FoundDocument.Title)), ("Тип", nameof(FoundDocument.TypeName)), ("Номер", nameof(FoundDocument.Number)), ("Дата", nameof(FoundDocument.DocumentDate)) })
            results.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = property == nameof(FoundDocument.Title) ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto });
        layout.Children.Add(results); Content = layout;
        controller.PropertyChanged += Changed;
        Loaded += async (_, _) => { codes.Focus(); await controller.RefreshAsync(); };
        UpdateState();
    }
    private Button Button(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(0, 0, 6, 0) };
        AutomationProperties.SetAutomationId(button, "Found." + id);
        button.Click += async (_, _) => { if (!closing) await action(); };
        return button;
    }
    private void Changed(object? sender, PropertyChangedEventArgs e) => UpdateState();
    private void UpdateState()
    {
        results.ItemsSource = controller.Items; status.Text = controller.Status;
        codes.IsEnabled = !controller.IsBusy;
        replace.IsEnabled = intersect.IsEnabled = add.IsEnabled = controller.CanSearch;
        refresh.IsEnabled = !controller.IsBusy;
        previous.IsEnabled = !controller.IsBusy && controller.Offset > 0;
        next.IsEnabled = !controller.IsBusy && controller.HasMore;
        cancel.IsEnabled = controller.IsBusy;
    }
    /// <summary>Cancels and drains the controller before releasing event subscriptions and allowing final close.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e); if (allowClose) return; e.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false;
        await controller.DisposeAsync(); controller.PropertyChanged -= Changed;
        // An already drained controller completes synchronously; defer Close until WPF leaves its current closing callback.
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
