using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace DocView.Presentation.Wpf;

/// <summary>Adds a folder chooser without replacing the editable path's binding or output authority.</summary>
internal static class FilesystemPathField
{
    internal static FrameworkElement WithFolderPicker(Window owner, TextBox input, string automationId)
    {
        var row = new DockPanel { LastChildFill = true };
        var browse = new Button { Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        CommandIcons.Toolbar(browse, "Path.BrowseFolder", "Выбрать папку…");
        AutomationProperties.SetAutomationId(browse, automationId);
        DockPanel.SetDock(browse, Dock.Right); row.Children.Add(browse); row.Children.Add(input);
        browse.Click += (_, _) =>
        {
            if (!input.IsEnabled) return;
            using var lifetime = new CancellationTokenSource();
            CancelEventHandler close = (_, _) => lifetime.Cancel();
            owner.Closing += close;
            try
            {
                var path = CancellableEditorFilePicker.SelectFolder(owner, lifetime.Token, input.Text);
                if (path is not null && input.IsEnabled)
                {
                    input.SetCurrentValue(TextBox.TextProperty, path);
                    input.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
                }
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error) when (error is Win32Exception or ArgumentException or System.IO.IOException)
            {
                MessageBox.Show(owner, "Не удалось открыть выбор папки. Путь можно ввести вручную.",
                    "Выбор папки", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { owner.Closing -= close; }
        };
        return row;
    }
}
