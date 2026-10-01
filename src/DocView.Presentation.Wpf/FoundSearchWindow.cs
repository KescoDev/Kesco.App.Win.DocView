using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>ID and XML search with explicit criterion review and the three operations on persisted found documents.</summary>
/// <remarks>MainWindow owns this modeless View. The controller owns all validation, writes, paging and cancellation.
/// Closing drains the controller. This slice does not yet replace the full legacy XML criterion editor.</remarks>
internal sealed class FoundSearchWindow : Window
{
    private readonly FoundSearchController controller;
    private readonly TextBox codes;
    private readonly TabControl inputTabs;
    private readonly TabItem xmlTab;
    private TextBox? xmlInput;
    private TextBlock? xmlReview;
    private Button? confirmXml, cancelReview;
    private readonly DataGrid results;
    private readonly TextBlock status;
    private readonly TextBlock integrityError;
    private readonly Button replace, intersect, add, refresh, previous, next, cancel;
    private bool closing, allowClose;
    internal FoundSearchWindow(FoundSearchController controller)
    {
        this.controller = controller;
        Title = "Поиск — Найденные"; Width = 900; Height = 760; MinWidth = 700; MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Found.Window");
        var layout = new DockPanel { Margin = new Thickness(12) };
        var criteria = new StackPanel(); DockPanel.SetDock(criteria, Dock.Top); layout.Children.Add(criteria);
        inputTabs = new TabControl(); criteria.Children.Add(inputTabs);
        var idPanel = new StackPanel { Margin = new Thickness(4) };
        idPanel.Children.Add(new TextBlock { Text = "Коды документов через запятую", Margin = new Thickness(0, 0, 0, 4) });
        codes = new TextBox { MaxLength = 110000, Padding = new Thickness(4) }; AutomationProperties.SetAutomationId(codes, "Found.Codes"); idPanel.Children.Add(codes);
        var idTab = new TabItem { Header = "По кодам", Content = idPanel };
        AutomationProperties.SetAutomationId(idTab, "Found.IdTab"); inputTabs.Items.Add(idTab);
        xmlTab = new TabItem { Header = "XML-критерии", IsEnabled = controller.SupportsXml };
        AutomationProperties.SetAutomationId(xmlTab, "Found.XmlTab"); inputTabs.Items.Add(xmlTab);
        var actions = new WrapPanel { Margin = new Thickness(0, 8, 0, 8) }; criteria.Children.Add(actions);
        replace = Button("Новый поиск", "Replace", () => SearchAsync(FoundSearchMode.Replace));
        intersect = Button("Искать в найденных", "Intersect", () => SearchAsync(FoundSearchMode.Intersect));
        add = Button("Добавить к найденным", "Add", () => SearchAsync(FoundSearchMode.Add));
        actions.Children.Add(replace); actions.Children.Add(intersect); actions.Children.Add(add);
        var footer = new StackPanel(); DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) }; AutomationProperties.SetAutomationId(status, "Found.Status"); footer.Children.Add(status);
        integrityError = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = System.Windows.Media.Brushes.Firebrick, Margin = new Thickness(0, 0, 0, 8) };
        AutomationProperties.SetAutomationId(integrityError, "Found.IntegrityError"); footer.Children.Add(integrityError);
        var navigation = new WrapPanel(); footer.Children.Add(navigation);
        refresh = Button("Обновить", "Refresh", controller.RefreshAsync);
        previous = Button("Назад", "Previous", () => controller.ChangePageAsync(-1));
        next = Button("Далее", "Next", () => controller.ChangePageAsync(1));
        cancel = Button("Отмена операции", "Cancel", () => { controller.Cancel(); return Task.CompletedTask; });
        foreach (var button in new[] { refresh, previous, next, cancel }) navigation.Children.Add(button);
        navigation.Children.Add(Button("Закрыть", "Close", () => { Close(); return Task.CompletedTask; }));
        results = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, EnableRowVirtualization = true, EnableColumnVirtualization = true, SelectionMode = DataGridSelectionMode.Single };
        ScrollViewer.SetCanContentScroll(results, true);
        VirtualizingPanel.SetVirtualizationMode(results, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(results, new VirtualizationCacheLength(0));
        AutomationProperties.SetAutomationId(results, "Found.Results");
        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FoundDocument.DocumentId)) { StringFormat = "Found.Document.{0}" }));
        results.RowStyle = rowStyle;
        foreach (var (header, property) in new[] { ("Код", nameof(FoundDocument.DocumentId)), ("Название", nameof(FoundDocument.Title)), ("Тип", nameof(FoundDocument.TypeName)), ("Номер", nameof(FoundDocument.Number)), ("Дата", nameof(FoundDocument.DocumentDate)) })
            results.Columns.Add(new DataGridTextColumn { Header = header, Binding = new Binding(property), Width = property == nameof(FoundDocument.Title) ? new DataGridLength(1, DataGridLengthUnitType.Star) : DataGridLength.Auto });
        layout.Children.Add(results); Content = layout;
        controller.PropertyChanged += Changed;
        inputTabs.SelectionChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.Source, inputTabs)) return;
            controller.InvalidateXmlReview();
            if (ReferenceEquals(inputTabs.SelectedItem, xmlTab)) EnsureXmlEditor();
        };
        Loaded += async (_, _) => { codes.Focus(); await controller.RefreshAsync(); };
        UpdateState();
    }
    /// <summary>Creates the optional XML editor/review only on first tab activation; hidden visuals are not eagerly built.</summary>
    private void EnsureXmlEditor()
    {
        if (xmlInput is not null) return;
        var panel = new StackPanel { Margin = new Thickness(4) };
        panel.Children.Add(new TextBlock { Text = "Поддерживаются свободная строка, коды, тип, название, номер, описание, дата, работа, выполнение, наличие электронной/печатной формы и изображений, хранилища, размер/страницы/формат изображений, получение факса, отправка/печать/сохранение изображений. Остальные XML-условия требуют подтверждения пропуска.", TextWrapping = TextWrapping.Wrap });
        xmlInput = new TextBox { AcceptsReturn = true, Height = 100, MaxLength = 262144, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Text = "<Options><Option name=\"КодДокумента\" value=\"\" /></Options>" };
        AutomationProperties.SetAutomationId(xmlInput, "Found.Xml"); panel.Children.Add(xmlInput);
        xmlInput.TextChanged += (_, _) => controller.InvalidateXmlReview();
        xmlReview = new TextBlock { TextWrapping = TextWrapping.Wrap };
        AutomationProperties.SetAutomationId(xmlReview, "Found.XmlReview");
        panel.Children.Add(new ScrollViewer { Content = xmlReview, Height = 80, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        var reviewActions = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        confirmXml = Button("Подтвердить пропуск условий", "ConfirmXml", controller.ConfirmXmlSearchAsync);
        cancelReview = Button("Отменить подтверждение", "CancelXml", () => { controller.InvalidateXmlReview(); return Task.CompletedTask; });
        reviewActions.Children.Add(confirmXml); reviewActions.Children.Add(cancelReview); panel.Children.Add(reviewActions);
        xmlTab.Content = panel; UpdateState();
    }
    /// <summary>Forwards the selected input surface and action; all parsing, confirmation and persistence remain in the controller.</summary>
    private Task SearchAsync(FoundSearchMode mode) => ReferenceEquals(inputTabs.SelectedItem, xmlTab)
        ? controller.SearchXmlAsync(xmlInput!.Text, mode) : controller.SearchAsync(codes.Text, mode);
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
        integrityError.Text = controller.IntegrityError;
        integrityError.Visibility = controller.IntegrityError.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        codes.IsEnabled = !controller.IsBusy;
        inputTabs.IsEnabled = !controller.IsBusy;
        if (xmlReview is not null) xmlReview.Text = controller.XmlReview;
        if (confirmXml is not null)
        {
            confirmXml.IsEnabled = controller.CanConfirmXml;
            confirmXml.Content = controller.IsUnrestrictedXmlConfirmation ? "Подтвердить поиск без ограничений" : "Подтвердить пропуск условий";
        }
        if (cancelReview is not null) cancelReview.IsEnabled = controller.CanConfirmXml;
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
