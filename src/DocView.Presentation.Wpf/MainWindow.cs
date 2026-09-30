using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Archive browser with navigation/work list on the left and the selected metadata card on the right.</summary>
/// <remarks>
/// Retains the composition from legacy MainFormDialog.Designer/resx. Owns the model until async close;
/// event-handler Tasks are awaited. Image opening, write commands and automatic read marking are not implemented.
/// </remarks>
internal sealed class MainWindow : Window
{
    private readonly ArchiveViewModel model;
    private readonly JsonFileLoggerProvider logs;
    private readonly ILogger logger;
    private readonly Button refresh, cancel, previous, next;
    private readonly TextBlock card;
    private bool closing, allowClose;

    /// <summary>Builds the archive sections entirely in C# and wires them to the independent presentation state.</summary>
    internal MainWindow(ArchiveViewModel model, bool demo, JsonFileLoggerProvider logs, ILogger logger)
    {
        this.model = model; this.logs = logs; this.logger = logger;
        Title = demo ? "Архив документов — тестовые данные" : "Архив документов";
        Width = 1220; Height = 800; MinWidth = 850; MinHeight = 560;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        DataContext = model;
        AutomationProperties.SetAutomationId(this, "DocView.MainWindow");
        var layout = new DockPanel();
        var toolbar = new ToolBar { Padding = new Thickness(6) };
        refresh = ActionButton("Обновить (F5)", "Archive.Refresh", model.RefreshAsync);
        cancel = ActionButton("Отмена (Esc)", "Archive.Cancel", () => { model.Cancel(); return Task.CompletedTask; });
        toolbar.Items.Add(refresh); toolbar.Items.Add(cancel); toolbar.Items.Add(new Separator());
        toolbar.Items.Add(new TextBlock { Text = demo ? "Тестовый архив · синтетические данные" : "Рабочий архив", Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        DockPanel.SetDock(toolbar, Dock.Top); layout.Children.Add(toolbar);
        var status = BoundText(nameof(model.Status), "Archive.Status");
        status.Padding = new Thickness(8); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status);
        var error = BoundText(nameof(model.Error), "Archive.Error");
        error.Foreground = Brushes.DarkRed; error.Padding = new Thickness(8, 2, 8, 2); error.TextWrapping = TextWrapping.Wrap;
        DockPanel.SetDock(error, Dock.Top); layout.Children.Add(error);

        // Legacy places the tree above the work list, beside the document surface.
        var split = new Grid();
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(460), MinWidth = 330 });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(5) });
        split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 300 });
        var left = new Grid();
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(220), MinHeight = 100 });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(5) });
        left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var tree = new TreeView { Margin = new Thickness(6), BorderBrush = Brushes.LightGray };
        AutomationProperties.SetAutomationId(tree, "Archive.Folders");
        tree.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Folders)));
        var treeStyle = new Style(typeof(TreeViewItem));
        treeStyle.Setters.Add(new Setter(HeaderedItemsControl.HeaderProperty, new Binding(nameof(FolderNode.Name))));
        treeStyle.Setters.Add(new Setter(ItemsControl.ItemsSourceProperty, new Binding(nameof(FolderNode.Children))));
        treeStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(FolderNode.AutomationId))));
        treeStyle.Setters.Add(new Setter(TreeViewItem.IsExpandedProperty, new Binding(nameof(FolderNode.IsRoot)) { Mode = BindingMode.OneTime }));
        tree.Resources[typeof(TreeViewItem)] = treeStyle;
        VirtualizingPanel.SetIsVirtualizing(tree, true); VirtualizingPanel.SetVirtualizationMode(tree, VirtualizationMode.Recycling);
        tree.SelectedItemChanged += async (_, e) => { if (e.NewValue is FolderNode folder) await RunAsync(() => model.SelectFolderAsync(folder)); };
        left.Children.Add(tree);
        var horizontal = new GridSplitter { Height = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Gainsboro };
        Grid.SetRow(horizontal, 1); left.Children.Add(horizontal);
        var list = new DockPanel { Margin = new Thickness(6) };
        var listTitle = new TextBlock { Text = "Документы в папке", FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 2, 0, 6) };
        DockPanel.SetDock(listTitle, Dock.Top); list.Children.Add(listTitle);
        var pager = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        previous = ActionButton("Назад", "Archive.PreviousPage", () => model.ChangePageAsync(-1));
        next = ActionButton("Далее", "Archive.NextPage", () => model.ChangePageAsync(1));
        pager.Children.Add(previous); pager.Children.Add(next);
        DockPanel.SetDock(pager, Dock.Bottom); list.Children.Add(pager);
        var documents = CreateDocumentGrid();
        documents.SelectionChanged += async (_, _) => await RunAsync(() => model.SelectDocumentAsync(documents.SelectedItem as WorkDocument));
        list.Children.Add(documents); Grid.SetRow(list, 2); left.Children.Add(list);
        split.Children.Add(left);
        var vertical = new GridSplitter { Width = 5, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Gainsboro };
        Grid.SetColumn(vertical, 1); split.Children.Add(vertical);
        var right = new DockPanel { Margin = new Thickness(20) };
        var heading = new TextBlock { Text = "Карточка документа", FontSize = 22, Margin = new Thickness(0, 0, 0, 16) };
        DockPanel.SetDock(heading, Dock.Top); right.Children.Add(heading);
        var scope = new TextBlock { Text = "Реквизиты · просмотр без изменения отметки прочтения", Foreground = Brushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 18) };
        DockPanel.SetDock(scope, Dock.Top); right.Children.Add(scope);
        card = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 15, LineHeight = 26 };
        AutomationProperties.SetAutomationId(card, "Archive.DocumentCard");
        right.Children.Add(new ScrollViewer { Content = card, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Grid.SetColumn(right, 2); split.Children.Add(right); layout.Children.Add(split); Content = layout;
        model.PropertyChanged += ModelChanged;
        Loaded += async (_, _) => await RunAsync(model.RefreshAsync);
        PreviewKeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5) { e.Handled = true; await RunAsync(model.RefreshAsync); }
            if (e.Key == Key.Escape) { e.Handled = true; model.Cancel(); }
        };
        UpdateState();
    }

    /// <summary>Creates the virtualized, read-only work grid with server-controlled ordering across pages.</summary>
    private DataGrid CreateDocumentGrid()
    {
        var grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, CanUserAddRows = false,
            CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Single,
            SelectionUnit = DataGridSelectionUnit.FullRow, EnableRowVirtualization = true, EnableColumnVirtualization = true,
            HeadersVisibility = DataGridHeadersVisibility.Column, RowHeaderWidth = 0, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal };
        AutomationProperties.SetAutomationId(grid, "Archive.Documents");
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Documents)));
        grid.Columns.Add(new DataGridCheckBoxColumn { Header = "Прочитан", Binding = new Binding(nameof(WorkDocument.IsRead)) { Mode = BindingMode.OneWay }, Width = 65 });
        void Column(string header, string property, int width, string? format = null) => grid.Columns.Add(new DataGridTextColumn
        { Header = header, Binding = new Binding(property) { StringFormat = format }, Width = width });
        Column("Название", nameof(WorkDocument.Title), 210); Column("Тип", nameof(WorkDocument.TypeName), 110);
        Column("Номер", nameof(WorkDocument.Number), 90); Column("Дата", nameof(WorkDocument.DocumentDate), 95, "dd.MM.yyyy");
        Column("Сообщение", nameof(WorkDocument.MessageAt), 135, "dd.MM.yyyy HH:mm");
        Column("Проведено", nameof(WorkDocument.AccountingMarks), 70); Column("Описание", nameof(WorkDocument.Description), 220);
        Column("Код", nameof(WorkDocument.DocumentId), 80);
        var rows = new Style(typeof(DataGridRow));
        rows.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(WorkDocument.WorkItemId)) { StringFormat = "Document.{0}" }));
        var unread = new DataTrigger { Binding = new Binding(nameof(WorkDocument.IsRead)), Value = false };
        unread.Setters.Add(new Setter(FontWeightProperty, FontWeights.Bold)); rows.Triggers.Add(unread); grid.RowStyle = rows;
        return grid;
    }

    private Button ActionButton(string caption, string id, Func<Task> action)
    {
        var button = new Button { Content = caption, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 5, 0) };
        AutomationProperties.SetAutomationId(button, id);
        button.Click += async (_, _) => await RunAsync(action);
        return button;
    }
    private static TextBlock BoundText(string property, string id)
    {
        var text = new TextBlock(); text.SetBinding(TextBlock.TextProperty, new Binding(property));
        AutomationProperties.SetAutomationId(text, id); return text;
    }
    private void ModelChanged(object? sender, PropertyChangedEventArgs e) => UpdateState();
    private void UpdateState()
    {
        refresh.IsEnabled = !closing && !model.IsBusy;
        cancel.IsEnabled = !closing && (model.IsBusy || model.IsCardBusy);
        previous.IsEnabled = !closing && !model.IsBusy && model.Offset > 0;
        next.IsEnabled = !closing && !model.IsBusy && model.HasMore;
        if (model.IsCardBusy) card.Text = "Загрузка реквизитов…";
        else if (model.Details is { } d)
            card.Text = $"{d.Title}\n\nТип: {d.TypeName}\nНомер: {d.Number}\nДата: {d.DocumentDate:dd.MM.yyyy}\nКод документа: {d.DocumentId}\n\n{d.Description}\n\nПризнак защиты: {d.Protection}\nСохранено: {d.SavedAt:dd.MM.yyyy HH:mm}\nИзменено: {d.ModifiedAt:dd.MM.yyyy HH:mm}\n\n" +
                (d.MainImageId is { } image ? $"Основное изображение: {image}. Просмотр изображений ещё недоступен." : "Основное изображение не назначено.");
        else card.Text = "Выберите документ в списке слева.";
    }

    /// <summary>Observes framework event tasks; expected archive errors are already represented by the model.</summary>
    private async Task RunAsync(Func<Task> action)
    {
        if (closing) return;
        try { await action(); }
        catch (Exception error) { logger.LogError("Presentation action failed: {ExceptionType}", error.GetType().Name); model.ShowInteractionFailure(); }
    }

    /// <summary>Cancels owned loads and drains diagnostics before permitting the final window close.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false;
        try { await model.DisposeAsync(); model.PropertyChanged -= ModelChanged; await logs.DisposeAsync(); }
        finally { allowClose = true; Close(); }
    }
}
