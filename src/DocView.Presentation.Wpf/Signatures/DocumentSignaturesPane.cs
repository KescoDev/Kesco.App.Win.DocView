using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Source signature region in the upper section beside variants, using a lazy expandable virtualized modern list.</summary>
/// <remarks>Owns its panel ViewModel; commands/options/receipt/history remain portable. Collapsed visual performs
/// no signature name read. Changing the actual content cancels/drains its prior command owner through Core.</remarks>
internal sealed class DocumentSignaturesPane : Expander, IAsyncDisposable
{
    private readonly DocumentSignaturePanelViewModel viewModel;
    private readonly DockPanel panel;
    private readonly ScrollViewer scroll;
    private readonly TextBlock status;
    private bool closing;
    internal DocumentSignaturesPane(DocumentSignaturePanelViewModel viewModel)
    {
        this.viewModel = viewModel; Header = "Подписи"; IsExpanded = false; Margin = new Thickness(0, 3, 0, 0);
        Background = SystemColors.WindowBrush; BorderBrush = SystemColors.ControlLightBrush; BorderThickness = new Thickness(1);
        AutomationProperties.SetAutomationId(this, "Signatures.Panel");
        panel = new DockPanel { MaxHeight = 150 };
        scroll = new ScrollViewer { Content = panel, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        Content = scroll;
        var actions = new WrapPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        void Action(string caption, string id, string command, object? parameter = null)
        { var button = new Button { Content = caption, Height = 23, Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 2, 4, 2), CommandParameter = parameter }; button.SetBinding(Button.CommandProperty, new Binding(command)); AutomationProperties.SetAutomationId(button, id); actions.Children.Add(button); }
        Action("Подписать", "Signatures.Add.Primary", nameof(DocumentSignaturesViewModel.AddCommand), DocumentSignatureKind.Primary);
        Action("Завершить", "Signatures.Add.Final", nameof(DocumentSignaturesViewModel.AddCommand), DocumentSignatureKind.Final);
        Action("Аннулировать", "Signatures.Add.Annul", nameof(DocumentSignaturesViewModel.AddCommand), DocumentSignatureKind.Annul);
        Action("Обновить", "Signatures.Reload", nameof(DocumentSignaturesViewModel.LoadCommand));
        var grid = new DataGrid
        {
            IsReadOnly = true,
            AutoGenerateColumns = false,
            CanUserAddRows = false,
            CanUserDeleteRows = false,
            CanUserSortColumns = false,
            EnableRowVirtualization = true,
            EnableColumnVirtualization = true,
            SelectionMode = DataGridSelectionMode.Single,
            HeadersVisibility = DataGridHeadersVisibility.Column
        };
        AutomationProperties.SetAutomationId(grid, "Signatures.Rows"); TypeSelectionWindow.Virtualize(grid);
        // Exact persisted identities keep automation/accessibility selection independent of localized row captions.
        var rowStyle = new Style(typeof(DataGridRow));
        rowStyle.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentSignatureRow.Id)) { StringFormat = "Signatures.Row.{0}" }));
        grid.RowStyle = rowStyle;
        void Column(string title, string path, double width) => grid.Columns.Add(new DataGridTextColumn { Header = title, Binding = new Binding(path), Width = width });
        Column("Действие", nameof(DocumentSignatureRow.Caption), 150); Column("За сотрудника", nameof(DocumentSignatureRow.EmployeeForCaption), 160); Column("Подписал", nameof(DocumentSignatureRow.ActorCaption), 160);
        grid.Columns.Add(DialogCaptions.Static(new DataGridTextColumn { Header = "Дата", Binding = new Binding(nameof(DocumentSignatureRow.At)) { Converter = new LocalDate() }, Width = 135 }, System.Windows.Controls.DataGridColumn.HeaderProperty));
        grid.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("Snapshot.Rows")); panel.Children.Add(grid);
        var remove = DialogCaptions.Static(new Button { Content = "Снять подпись", Height = 23, Padding = new Thickness(5, 1, 5, 1), Margin = new Thickness(0, 2, 0, 2) }, ContentControl.ContentProperty); remove.SetBinding(Button.CommandProperty, new Binding(nameof(DocumentSignaturesViewModel.RemoveCommand)));
        remove.SetBinding(Button.CommandParameterProperty, new Binding("SelectedItem.Id") { Source = grid }); AutomationProperties.SetAutomationId(remove, "Signatures.Remove"); actions.Children.Add(remove);
        status = new TextBlock { TextWrapping = TextWrapping.Wrap }; AutomationProperties.SetAutomationId(status, "Signatures.Status"); DockPanel.SetDock(status, Dock.Top); panel.Children.Insert(0, status);
        Expanded += (_, _) => { if (!closing) viewModel.SetVisible(true); }; Collapsed += (_, _) => { if (!closing) viewModel.SetVisible(false); };
        viewModel.PropertyChanged += Changed; Changed(this, new(null));
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closing) return; panel.DataContext = viewModel.Active;
        status.DataContext = viewModel.Active; status.SetBinding(TextBlock.TextProperty, new Binding(nameof(DocumentSignaturesViewModel.Status)) { FallbackValue = viewModel.Status });
    }
    /// <summary>Called by this window's header fitting; all actions/rows remain reachable within the finite visual budget.</summary>
    internal void SetHeightBudget(double height)
    {
        if (closing) return;
        MaxHeight = height; scroll.MaxHeight = Math.Max(24, height - 24);
    }
    /// <summary>Detaches input and drains the portable active owner/queue before the surrounding content surface closes.</summary>
    public async ValueTask DisposeAsync() { if (closing) return; closing = true; viewModel.PropertyChanged -= Changed; await viewModel.DisposeAsync(); panel.DataContext = null; }
    private sealed class LocalDate : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is DateTime date ? DateTime.SpecifyKind(date, DateTimeKind.Utc).ToLocalTime().ToString("g", culture) : "";
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
