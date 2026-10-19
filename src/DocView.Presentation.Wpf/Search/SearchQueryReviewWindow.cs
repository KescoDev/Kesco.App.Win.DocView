using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное предупреждение: сохранённый запрос не пропускает неподдерживаемые условия XML скрыто.</summary>
/// <remarks>Replaces the source yes/no warning with its approved bounded condition review. It owns no search
/// task: completion returns the user's answer; the main window then awaits the controller operation.
/// Closing, owner shutdown or invalidated review means No. No modal message loop or synchronous wait.</remarks>
internal sealed class SearchQueryReviewWindow : Window
{
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly SearchResultsViewModel controller;
    private bool accepted;
    internal SearchQueryReviewWindow(SearchResultsViewModel controller)
    {
        LegacyParityVisuals.Dialog(this);
        this.controller = controller;
        Title = "Поиск документов";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = 520; Height = 300; MinWidth = 360; MinHeight = 220;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Found.QueryReview.Window");
        var panel = new DockPanel { Margin = new Thickness(12) }; Content = panel;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(buttons, Dock.Bottom); panel.Children.Add(buttons);
        var yes = DialogCaptions.Static(new Button { Content = "Да", MinWidth = 75, Margin = new Thickness(4) }, ContentControl.ContentProperty);
        var no = DialogCaptions.Static(new Button { Content = "Нет", MinWidth = 75, Margin = new Thickness(4), IsDefault = true, IsCancel = true }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(yes, "Found.QueryReview.Confirm");
        AutomationProperties.SetAutomationId(no, "Found.QueryReview.Cancel");
        buttons.Children.Add(yes); buttons.Children.Add(no);
        var prompt = new TextBlock { Text = controller.Status, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(prompt, Dock.Top); panel.Children.Add(prompt);
        panel.Children.Add(DialogCaptions.Named(new TextBox
        {
            Text = controller.ReviewText,
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        }, "Параметры поиска"));
        yes.Click += (_, _) => { accepted = controller.NeedsConfirmation; Close(); };
        no.Click += (_, _) => Close();
        Loaded += (_, _) => no.Focus();
        controller.PropertyChanged += Changed;
        Closed += (_, _) => { controller.PropertyChanged -= Changed; completion.TrySetResult(accepted && controller.NeedsConfirmation); };
    }
    private void Changed(object? sender, PropertyChangedEventArgs args) { if (!controller.NeedsConfirmation) Close(); }
    /// <summary>Завершается при фактическом закрытии; закрытие основного владельца также завершает ожидаемую задачу.</summary>
    internal Task<bool> CompleteAsync() { Show(); return completion.Task; }
}
