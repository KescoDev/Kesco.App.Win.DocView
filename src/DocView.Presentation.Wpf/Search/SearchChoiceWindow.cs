using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Application;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Исходные вертикальные флажки формата и способа передачи с автоматическим размером и унаследованной нижней областью 40 пикселей.</summary>
/// <remarks>Legacy computes content dimensions from measured checkbox captions; WPF measures the same order
/// instead of hard-coding a guessed resource size. Core owns flag constraints. This View creates no background
/// task beyond its awaited close completion, and returns a detached value patch only after OK.</remarks>
internal sealed class SearchChoiceWindow : Window, IOwnedLookupWindow
{
    private readonly TaskCompletionSource<IReadOnlyDictionary<string, string>?> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private IReadOnlyDictionary<string, string>? result;
    internal SearchChoiceWindow(SearchEditorOption option)
    {
        var draft = new SearchChoiceDraft(option);
        Title = SearchSourceCatalog.Find(option.Name)!.Caption; SizeToContent = SizeToContent.WidthAndHeight;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        FontFamily = new FontFamily("Microsoft Sans Serif"); FontSize = 11;
        AutomationProperties.SetAutomationId(this, "Found.Choice.Window");
        var panel = new DockPanel { MinWidth = 168, Background = InterfaceBrushes.Control }; Content = panel;
        var footer = new Grid { Height = 40 }; DockPanel.SetDock(footer, Dock.Bottom); panel.Children.Add(footer);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Width = 168 }; footer.Children.Add(actions);
        var ok = new Button { Content = "OK", IsDefault = true, Width = 75, Height = 23, Margin = new Thickness(8, 0, 0, 0) };
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true, Width = 75, Height = 23, Margin = new Thickness(5, 0, 0, 0) }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(ok, "Found.Choice.OK"); AutomationProperties.SetAutomationId(cancel, "Found.Choice.Cancel");
        actions.Children.Add(ok); actions.Children.Add(cancel);
        var choices = new StackPanel { Margin = new Thickness(10, 3, 10, 6) }; panel.Children.Add(choices);
        var controls = new Dictionary<int, CheckBox>(); bool synchronizing = false;
        foreach (var choice in draft.Choices)
        {
            var check = new CheckBox { Content = choice.Caption, IsChecked = draft.Selected(choice.Bit), Margin = new Thickness(3) };
            AutomationProperties.SetAutomationId(check, $"Found.Choice.{choice.Bit}"); choices.Children.Add(check); controls.Add(choice.Bit, check);
            RoutedEventHandler changed = (_, _) =>
            {
                if (synchronizing) return;
                draft.Set(choice.Bit, check.IsChecked == true);
                synchronizing = true;
                try { foreach (var item in controls) item.Value.IsChecked = draft.Selected(item.Key); }
                finally { synchronizing = false; }
            };
            check.Checked += changed; check.Unchecked += changed;
        }
        ok.Click += (_, _) => { result = new Dictionary<string, string> { ["value"] = draft.Value }; Close(); };
        cancel.Click += (_, _) => Close(); Closed += (_, _) => completion.TrySetResult(result);
    }
    /// <summary>Возвращается при фактическом закрытии; исходный XML остаётся у зафиксированного сеанса редактора вызывающей стороны.</summary>
    internal Task<IReadOnlyDictionary<string, string>?> EditAsync() { Show(); return completion.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync() { Close(); return completion.Task; }
}
