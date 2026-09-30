using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

/// <summary>Modeless, owner-scoped replacement for legacy EnterStringDialog used by work-folder create and rename.</summary>
/// <remarks>
/// C# visual tree with entry/save/cancel and inline validation. Owns the operation model; close asynchronously
/// cancels/observes its one save. MainWindow applies the confirmed result and restores refresh commands on Closed.
/// No SQL, hidden modal wait or global input dispatch is performed here.
/// </remarks>
internal sealed class FolderNameWindow : Window
{
    private readonly IFolderNameEditor model;
    private readonly TextBox input;
    private readonly TextBlock status;
    private readonly Button save;
    private bool closing, allowClose;

    internal FolderNameWindow(IFolderNameEditor model, bool create = false)
    {
        this.model = model;
        string prefix = create ? "FolderCreate" : "FolderRename";
        Title = create ? "Создать папку" : "Переименовать папку"; Width = 470; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, prefix + ".Window");
        var layout = new StackPanel { Margin = new Thickness(16) };
        layout.Children.Add(new TextBlock { Text = "Название папки", Margin = new Thickness(0, 0, 0, 6) });
        input = new TextBox { Text = model.InitialName, MaxLength = 32767, Padding = new Thickness(4) };
        AutomationProperties.SetAutomationId(input, prefix + ".Name"); AutomationProperties.SetName(input, "Название папки");
        layout.Children.Add(input);
        layout.Children.Add(new TextBlock { Text = create ? "Название: не более 50 символов." : "Сохраняются первые 50 символов названия.", Foreground = Brushes.DimGray, Margin = new Thickness(0, 6, 0, 0) });
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.DarkRed, Margin = new Thickness(0, 8, 0, 8) };
        AutomationProperties.SetAutomationId(status, prefix + ".Status"); layout.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        save = new Button { Content = create ? "Создать" : "Сохранить", IsDefault = true, Padding = new Thickness(12, 5, 12, 5), Margin = new Thickness(0, 0, 8, 0) };
        AutomationProperties.SetAutomationId(save, prefix + ".Save");
        save.Click += async (_, _) => { await model.SaveAsync(input.Text); if (!closing && model.IsComplete) Close(); };
        var cancel = new Button { Content = "Отмена", IsCancel = true, Padding = new Thickness(12, 5, 12, 5) };
        AutomationProperties.SetAutomationId(cancel, prefix + ".Cancel"); cancel.Click += (_, _) => Close();
        buttons.Children.Add(save); buttons.Children.Add(cancel); layout.Children.Add(buttons); Content = layout;
        model.PropertyChanged += ModelChanged;
        Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        save.IsEnabled = !closing && !model.IsBusy && !model.RequiresRefresh && model.SavedFolder is null;
        input.IsEnabled = !closing && !model.IsBusy && !model.RequiresRefresh;
        status.Text = model.IsBusy ? "Сохранение…" : model.Error;
    }

    /// <summary>Used both by the Cancel button and owner shutdown; lifetime disposal observes the in-flight write.</summary>
    internal Task FinishAsync() => model.DisposeAsync().AsTask();

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false;
        await FinishAsync(); model.PropertyChanged -= ModelChanged;
        // Dispose can complete synchronously. Queue the final Close after WPF leaves its current Closing callback.
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
