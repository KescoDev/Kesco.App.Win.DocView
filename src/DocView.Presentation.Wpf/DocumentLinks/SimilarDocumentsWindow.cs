using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный SimilarDocs: видимые кандидаты, фильтры лиц и даты и отдельные действия сохранения, объединения и отмены.</summary>
/// <remarks>Borrows the frozen-review ViewModel owned by the property-save workflow. No merge, Found write or
/// hidden-document preview occurs in this View. The owner drains reads after the actual decision window closes.</remarks>
internal sealed class SimilarDocumentsWindow : Window, IOwnedLookupWindow
{
    private readonly SimilarDocumentsViewModel viewModel;
    private readonly TaskCompletionSource<SimilarDocumentDecision> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private SimilarDocumentDecision result = new(SimilarDocumentChoice.Cancel);
    private readonly Button leave, merge;
    private readonly IncrementalRows59<SimilarDocument> rows = new();
    private readonly IncrementalGrid59 incremental;
    private bool rendering;
    internal CandidateMenuActions60? MenuActions60 { get; }
    internal SimilarDocumentsWindow(SimilarDocumentsViewModel viewModel, CandidateMenuActions60? menuActions = null)
    {
        MenuActions60 = menuActions;
        this.viewModel = viewModel; DataContext = viewModel; Title = "Похожие документы"; DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 650; Height = 390;
        MinWidth = 620; MinHeight = 340; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        LegacyParityVisuals.Dialog(this);
        AutomationProperties.SetAutomationId(this, "Properties.Similar.Window");
        var panel = new DockPanel { Margin = new Thickness(8) }; Content = panel;
        var introduction = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        introduction.ColumnDefinitions.Add(new() { Width = new GridLength(1, GridUnitType.Star) });
        introduction.ColumnDefinitions.Add(new() { Width = new GridLength(200) });
        DockPanel.SetDock(introduction, Dock.Top); panel.Children.Add(introduction);
        var message = DialogCaptions.Static(new TextBlock { Text = "Найдены похожие документы. Оставьте текущий документ или выберите документ для объединения.", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }, TextBlock.TextProperty);
        introduction.Children.Add(message);
        var filters = new StackPanel { Margin = new Thickness(8, 0, 0, 0) }; Grid.SetColumn(filters, 1); introduction.Children.Add(filters);
        Button Mode(string text, string id, SimilarDocumentMode mode)
        { var button = new Button { Content = text, MinWidth = 90, Height = 23, Margin = new Thickness(0, 0, 0, 4), Command = viewModel.LoadCommand, CommandParameter = new SimilarDocumentViewport(mode, 0) }; AutomationProperties.SetAutomationId(button, id); filters.Children.Add(button); return button; }
        Mode("По типу", "Properties.Similar.Type", SimilarDocumentMode.TypeDefault); Mode("Лица и дата", "Properties.Similar.PersonDate", SimilarDocumentMode.PersonsAndDate); Mode("Дата", "Properties.Similar.Date", SimilarDocumentMode.Date);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        Button Action(string text, string id, Action execute)
        { var button = new Button { Content = text, MinWidth = 90, Height = 26, Margin = new Thickness(5, 0, 0, 0) }; AutomationProperties.SetAutomationId(button, id); button.Click += (_, _) => execute(); actions.Children.Add(button); return button; }
        leave = Action("Оставить", "Properties.Similar.Leave", () => Decide(new(SimilarDocumentChoice.KeepOwn)));
        merge = Action("Объединить", "Properties.Similar.Merge", () => Decide(new(SimilarDocumentChoice.Merge, viewModel.SelectedDocumentId)));
        var cancel = Action("Отмена", "Properties.Similar.Cancel", () => Close()); cancel.IsCancel = cancel.IsDefault = true;
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) }; status.SetBinding(TextBlock.TextProperty, new Binding(nameof(viewModel.Status))); DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        var grid = new DataGrid { IsReadOnly = true, AutoGenerateColumns = false, CanUserAddRows = false, CanUserDeleteRows = false, CanUserSortColumns = false, SelectionMode = DataGridSelectionMode.Single, EnableRowVirtualization = true, EnableColumnVirtualization = true, HeadersVisibility = DataGridHeadersVisibility.Column };
        DocumentRowSelection60.Apply(grid);
        AutomationProperties.SetAutomationId(grid, "Properties.Similar.Documents"); TypeSelectionWindow.Virtualize(grid);
        void Column(string caption, string property, double width) => grid.Columns.Add(new DataGridTextColumn { Header = caption, Binding = new Binding(property), Width = width });
        Column("Документ", nameof(SimilarDocument.Name), 160); Column("Тип", nameof(SimilarDocument.TypeName), 120); Column("Номер", nameof(SimilarDocument.Number), 100); Column("Дата", nameof(SimilarDocument.Date), 95);
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Описание", Binding = new Binding(nameof(SimilarDocument.Description)), Width = new DataGridLength(1, DataGridLengthUnitType.Star) }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.ItemsSource = rows.Items; grid.SelectionChanged += (_, _) => { if (!rendering) viewModel.Select((grid.SelectedItem as SimilarDocument)?.DocumentId); }; panel.Children.Add(grid);
        incremental = new(grid, () => !viewModel.IsAppending && !viewModel.LoadCommand.IsRunning && viewModel.Page?.HasMore == true,
            () => viewModel.Page?.Items.Length ?? 0, viewModel.LoadMoreAsync, _ => { });
        var retry = new MenuItem { Header = "Повторить дозагрузку" }; retry.Click += (_, _) => incremental.Retry();
        grid.ContextMenu = new ContextMenu(); grid.ContextMenu.Items.Add(retry);
        if (MenuActions60 is { } menus) CandidateDocumentMenu60.Install(grid,
            row => (row as SimilarDocument)?.DocumentId, menus.CanShow, menus.ShowAsync, menus.RightsAsync,
            () => IsVisible && !completion.Task.IsCompleted, error => status.Text = error.Message);
        viewModel.PropertyChanged += Changed; viewModel.LoadCommand.PropertyChanged += Changed;
        Closed += (_, _) => { incremental.Dispose(); viewModel.PropertyChanged -= Changed; viewModel.LoadCommand.PropertyChanged -= Changed; completion.TrySetResult(result); }; Update();
    }
    private void Decide(SimilarDocumentDecision decision) { if (viewModel.Accepts(decision)) { result = decision; Close(); } }
    private void Changed(object? sender, PropertyChangedEventArgs args) => Update();
    private void Update()
    {
        leave.IsEnabled = viewModel.Accepts(new(SimilarDocumentChoice.KeepOwn));
        merge.IsEnabled = viewModel.Accepts(new(SimilarDocumentChoice.Merge, viewModel.SelectedDocumentId));
        rendering = true;
        try { rows.Set(viewModel.Page?.Items.ToArray() ?? []); }
        finally { rendering = false; }
        incremental.Update(viewModel.Mode);
    }
    /// <summary>Возвращается только после фактического закрытия; владелец свойств перепроверяет зафиксированный выбор.</summary>
    internal Task<SimilarDocumentDecision> PickAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
