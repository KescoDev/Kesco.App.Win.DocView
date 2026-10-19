using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное асинхронное предупреждение поиска с необязательной ограниченной проверкой XML и явными «Да/Нет».</summary>
/// <remarks>Used for approved DIV-008 review and source zero-results retry. No execution occurs inside this View;
/// owner closure means No and releases the caller's awaited task. User text remains outside operational logs.</remarks>
internal sealed class SearchDecisionWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<bool> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool accepted;
    internal SearchDecisionWindow(string prompt, string details = "")
    {
        Title = "Поиск документа";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty); Width = details.Length == 0 ? 430 : 520; Height = details.Length == 0 ? 165 : 300;
        LegacyParityVisuals.Dialog(this);
        if (details.Length == 0) { SizeToContent = SizeToContent.Height; MinHeight = 140; MaxHeight = 420; }
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ResizeMode = ResizeMode.NoResize;
        AutomationProperties.SetAutomationId(this, "Found.Decision.Window");
        var panel = new DockPanel { Margin = new Thickness(12) }; Content = panel;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Bottom); panel.Children.Add(actions);
        var yes = DialogCaptions.Static(new Button { Content = "Да", Width = 75, Height = 23, Margin = new Thickness(4) }, ContentControl.ContentProperty);
        var no = DialogCaptions.Static(new Button { Content = "Нет", Width = 75, Height = 23, Margin = new Thickness(4), IsDefault = true, IsCancel = true }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(yes, "Found.Decision.Yes"); AutomationProperties.SetAutomationId(no, "Found.Decision.No");
        actions.Children.Add(yes); actions.Children.Add(no);
        var text = new TextBlock { Text = prompt, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
        var promptScroll = CompletedDialogVisuals.Prompt(text, details.Length == 0 ? 280 : 70);
        DockPanel.SetDock(promptScroll, Dock.Top); panel.Children.Add(promptScroll);
        if (details.Length > 0) panel.Children.Add(DialogCaptions.Named(new TextBox { Text = details, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, VerticalScrollBarVisibility = ScrollBarVisibility.Auto }, "Параметры поиска"));
        yes.Click += (_, _) => { accepted = true; Close(); }; no.Click += (_, _) => Close();
        Closed += (_, _) => completion.TrySetResult(accepted);
    }
    /// <summary>Завершается только при фактическом закрытии; последующая операция принадлежит вызывающей стороне.</summary>
    internal Task<bool> AskAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
