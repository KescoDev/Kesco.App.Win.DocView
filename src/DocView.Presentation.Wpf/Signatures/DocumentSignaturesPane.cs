using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using DocView.Domain;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Legacy signDocumentPanel: visible compact rows, link actions and per-row removal.</summary>
internal sealed class DocumentSignaturesPane : Border, IAsyncDisposable
{
    private readonly DocumentSignaturePanelViewModel viewModel;
    private readonly DockPanel panel = new();
    private readonly ListView rows = new() { BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Single };
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock target = new() { FontWeight = FontWeights.Bold, Margin = new Thickness(2) };
    private bool closing;
    public AsyncUiCommand OpenEmployeeCommand => viewModel.OpenEmployeeCommand;
    internal DocumentSignaturesPane(DocumentSignaturePanelViewModel viewModel)
    {
        this.viewModel = viewModel; Background = SystemColors.WindowBrush; BorderBrush = SystemColors.ControlDarkBrush;
        BorderThickness = new Thickness(1); Child = panel;
        AutomationProperties.SetAutomationId(this, "Signatures.Panel");
        AutomationProperties.SetAutomationId(rows, "Signatures.Rows");
        DockPanel.SetDock(target, Dock.Top); panel.Children.Add(target);
        DockPanel.SetDock(status, Dock.Bottom); panel.Children.Add(status);
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(DocumentSignaturePanelViewModel.DisplayStatus)) { Source = viewModel });
        var actions = new WrapPanel(); DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        void Action(string caption, string id, DocumentSignatureKind kind)
        {
            var button = new Button { Content = new TextBlock { Text = caption, TextDecorations = TextDecorations.Underline },
                BorderThickness = new Thickness(0), Background = Brushes.Transparent, Foreground = Brushes.CornflowerBlue,
                Padding = new Thickness(2), Margin = new Thickness(0, 0, 4, 0), CommandParameter = kind };
            button.SetBinding(Button.CommandProperty, new Binding(nameof(DocumentSignaturesViewModel.AddCommand)));
            button.SetBinding(VisibilityProperty, new Binding("Snapshot") { Converter = new ActionVisibility(kind) });
            AutomationProperties.SetAutomationId(button, id); DialogCaptions.Name(button, caption); actions.Children.Add(button);
        }
        Action("подписать", "Signatures.Add.Primary", DocumentSignatureKind.Primary);
        Action("выполнено — работа завершена", "Signatures.Add.Final", DocumentSignatureKind.Final);
        Action("аннулировать", "Signatures.Add.Annul", DocumentSignatureKind.Annul);
        var reload = new Button { Content = CommandIcons.Content("Document.Refresh", "Обновить подписи", iconOnly: true),
            ToolTip = "Обновить подписи", BorderThickness = new Thickness(0), Background = Brushes.Transparent };
        reload.SetBinding(Button.CommandProperty, new Binding(nameof(DocumentSignaturesViewModel.LoadCommand)));
        AutomationProperties.SetAutomationId(reload, "Signatures.Reload"); actions.Children.Add(reload);
        var view = new GridView();
        view.Columns.Add(new GridViewColumn { Width = 110, DisplayMemberBinding = new Binding(nameof(DocumentSignatureRow.Caption)) });
        view.Columns.Add(new GridViewColumn { Width = 155, CellTemplate = EmployeeTemplate() });
        view.Columns.Add(new GridViewColumn { Width = 125, DisplayMemberBinding = new Binding(nameof(DocumentSignatureRow.At)) { Converter = new LocalDate() } });
        var remove = new FrameworkElementFactory(typeof(Button));
        var removeImage = new FrameworkElementFactory(typeof(Image));
        removeImage.SetValue(Image.SourceProperty, CommandIcons.Create("Signatures.Remove")!.Source);
        removeImage.SetValue(WidthProperty, 16d); removeImage.SetValue(HeightProperty, 16d);
        removeImage.SetValue(IsHitTestVisibleProperty, false); remove.AppendChild(removeImage);
        remove.SetValue(FrameworkElement.ToolTipProperty, "Снять подпись");
        remove.SetValue(Control.BorderThicknessProperty, new Thickness(0)); remove.SetValue(Control.BackgroundProperty, Brushes.Transparent);
        remove.SetBinding(Button.CommandProperty, new Binding("DataContext.RemoveCommand") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(ListView), 1) });
        remove.SetBinding(Button.CommandParameterProperty, new Binding(nameof(DocumentSignatureRow.Id)));
        remove.SetBinding(VisibilityProperty, new Binding(nameof(DocumentSignatureRow.CanRemove)) { Converter = new BooleanToVisibilityConverter() });
        remove.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentSignatureRow.Id)) { StringFormat = "Signatures.Remove.{0}" });
        remove.SetValue(AutomationProperties.NameProperty, "Снять подпись");
        view.Columns.Add(new GridViewColumn { Width = 23, CellTemplate = new DataTemplate { VisualTree = remove } });
        SizeChanged += (_, _) =>
        {
            view.Columns[0].Width = 76;
            view.Columns[1].Width = Math.Max(80, ActualWidth - 76 - 125 - 23 - 10);
        };
        var header = new Style(typeof(GridViewColumnHeader)); header.Setters.Add(new Setter(HeightProperty, 0d));
        view.ColumnHeaderContainerStyle = header; rows.View = view;
        VirtualizingPanel.SetIsVirtualizing(rows, true); VirtualizingPanel.SetVirtualizationMode(rows, VirtualizationMode.Recycling);
        rows.SetBinding(ItemsControl.ItemsSourceProperty, new Binding("Snapshot.Rows"));
        var style = new Style(typeof(ListViewItem));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(DocumentSignatureRow.Id)) { StringFormat = "Signatures.Row.{0}" }));
        style.Setters.Add(new Setter(ToolTipProperty, new Binding(".") { Converter = new Signer() })); rows.ItemContainerStyle = style;
        panel.Children.Add(rows);
        Loaded += (_, _) => viewModel.SetVisible(IsVisible);
        IsVisibleChanged += (_, _) => { if (!closing) viewModel.SetVisible(IsVisible); };
        viewModel.PropertyChanged += Changed; Changed(null, new(null));
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        if (closing) return;
        panel.DataContext = viewModel.Active;
        target.Text = viewModel.Active?.Scope.ImageId is { } id ? "Подписи изображения №" + id : "Подписи документа";
    }
    internal void SetHeightBudget(double height) { if (!closing) MaxHeight = height; }
    public async ValueTask DisposeAsync()
    { if (closing) return; closing = true; viewModel.PropertyChanged -= Changed; await viewModel.DisposeAsync(); panel.DataContext = null; }
    private static DataTemplate EmployeeTemplate()
    {
        var group = new FrameworkElementFactory(typeof(StackPanel)); group.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        void Link(string caption, string identity, bool represented)
        {
            var link = new FrameworkElementFactory(typeof(Button));
            var text = new FrameworkElementFactory(typeof(TextBlock)); text.SetBinding(TextBlock.TextProperty, new Binding(caption));
            text.SetValue(TextBlock.TextDecorationsProperty, TextDecorations.Underline); text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(MaxWidthProperty, 110d); link.AppendChild(text);
            link.SetValue(Control.BackgroundProperty, Brushes.Transparent); link.SetValue(Control.BorderThicknessProperty, new Thickness(0));
            link.SetValue(Control.PaddingProperty, new Thickness(0)); link.SetValue(Control.ForegroundProperty, Brushes.CornflowerBlue);
            link.SetBinding(ToolTipProperty, new Binding(caption)); link.SetBinding(AutomationProperties.NameProperty, new Binding(caption));
            link.SetBinding(AutomationProperties.AutomationIdProperty, new Binding(identity) { StringFormat = "Signatures.Employee.{0}" });
            link.SetBinding(Button.CommandProperty, new Binding(nameof(OpenEmployeeCommand)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DocumentSignaturesPane), 1) });
            link.SetBinding(Button.CommandParameterProperty, new Binding(identity));
            if (represented) link.SetBinding(VisibilityProperty, new Binding(".") { Converter = new DifferentEmployee() });
            group.AppendChild(link);
        }
        Link(nameof(DocumentSignatureRow.EmployeeForCaption), nameof(DocumentSignatureRow.EmployeeForId), true);
        var slash = new FrameworkElementFactory(typeof(TextBlock)); slash.SetValue(TextBlock.TextProperty, " / ");
        slash.SetBinding(VisibilityProperty, new Binding(".") { Converter = new DifferentEmployee() }); group.AppendChild(slash);
        Link(nameof(DocumentSignatureRow.ActorCaption), nameof(DocumentSignatureRow.ActorId), false);
        return new DataTemplate { VisualTree = group };
    }
    private sealed class DifferentEmployee : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) =>
            value is DocumentSignatureRow row && row.EmployeeForId != row.ActorId ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
    private sealed class Signer : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) => value is DocumentSignatureRow row
            ? row.EmployeeForId == row.ActorId ? row.ActorCaption : row.EmployeeForCaption + " / " + row.ActorCaption : "";
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
    private sealed class LocalDate : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) => value is DateTime date
            ? (date.Kind == DateTimeKind.Utc ? date.ToLocalTime() : date).ToString("dd.MM.yyyy HH:mm:ss", culture) : "";
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
    private sealed class ActionVisibility(DocumentSignatureKind kind) : IValueConverter
    {
        public object Convert(object value, Type target, object parameter, CultureInfo culture) =>
            value is DocumentSignatureSnapshot snapshot && snapshot.CanAdd(kind) ? Visibility.Visible : Visibility.Collapsed;
        public object ConvertBack(object value, Type target, object parameter, CultureInfo culture) => Binding.DoNothing;
    }
}
