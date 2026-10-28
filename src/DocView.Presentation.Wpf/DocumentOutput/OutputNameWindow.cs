using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Owner-scoped detached output filename; cancel never changes the admitted source or its name.</summary>
internal sealed class OutputNameWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<string?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private string? result;
    private bool shown;
    internal OutputNameWindow(string current, string automatic)
    {
        Title = "Имя документа"; LegacyParityVisuals.Dialog(this); ShowInTaskbar = false;
        ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Output.Name.Window");
        var panel = new StackPanel { Width = 300, Margin = new Thickness(8) }; Content = panel;
        var input = new TextBox { Text = string.IsNullOrEmpty(current) ? automatic : current, MaxLength = 32767, Height = 50, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, BorderThickness = new Thickness(0), Margin = new Thickness(5) }; AutomationProperties.SetAutomationId(input, "Output.Name.Value"); panel.Children.Add(input);
        var restore = new Button { Content = "Вернуть стандартное имя документа", Height = 20, Margin = new Thickness(5), IsEnabled = !string.IsNullOrEmpty(current) }; AutomationProperties.SetAutomationId(restore, "Output.Name.Restore"); panel.Children.Add(restore);
        restore.Click += (_, _) => input.Text = automatic;
        input.TextChanged += (_, _) => restore.IsEnabled = input.Text != automatic;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0) };
        var ok = new Button { Content = "OK", Width = 75, Height = 23, IsDefault = true };
        var cancel = new Button { Content = "Отмена", Width = 75, Height = 23, IsCancel = true, Margin = new Thickness(6, 0, 0, 0) };
        AutomationProperties.SetAutomationId(ok, "Output.Name.Accept"); AutomationProperties.SetAutomationId(cancel, "Output.Name.Cancel");
        ok.Click += (_, _) => { var invalid = System.IO.Path.GetInvalidFileNameChars().ToHashSet(); string repaired = new(input.Text.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()); result = repaired == automatic ? "" : repaired; Close(); }; cancel.Click += (_, _) => Close();
        actions.Children.Add(ok); actions.Children.Add(cancel); panel.Children.Add(actions);
        Loaded += (_, _) => { input.Focus(); input.SelectAll(); }; Closed += (_, _) => completion.TrySetResult(result);
    }
    internal Task<string?> PickAsync()
    {
        if (!shown && !completion.Task.IsCompleted) { shown = true; Show(); }
        else if (IsVisible) Activate();
        return completion.Task;
    }
    public Task CloseOwnedAsync() { if (!completion.Task.IsCompleted) Close(); return completion.Task; }
}
