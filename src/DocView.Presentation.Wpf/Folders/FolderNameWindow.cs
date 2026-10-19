using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Data;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Presentation.Wpf;

/// <summary>Немодальная замена прежнего EnterStringDialog в области владельца для создания и переименования рабочих папок.</summary>
/// <remarks>
/// C# visual tree with entry/save/cancel and inline validation. Owns the operation model; close asynchronously
/// cancels/observes its one save. MainWindow applies the confirmed result and restores refresh commands on Closed.
/// No SQL, hidden modal wait or global input dispatch is performed here.
/// </remarks>
internal sealed class FolderNameWindow : Window
{
    private readonly FolderNameEditorViewModel model;
    private readonly TextBox input;
    private readonly TextBlock status;
    private readonly Button save;
    private bool closing, allowClose;

    internal FolderNameWindow(IFolderNameEditor operation, bool create = false, ILogger? logger = null)
    {
        model = new(operation, logger ?? NullLogger<FolderNameEditorViewModel>.Instance); DataContext = model;
        string prefix = create ? "FolderCreate" : "FolderRename";
        Title = create ? "Создать папку" : "Переименовать папку"; SizeToContent = SizeToContent.WidthAndHeight;
        DesktopLanguagePresentation.Mark(this, Window.TitleProperty);
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false;
        AutomationProperties.SetAutomationId(this, prefix + ".Window");
        LegacyParityVisuals.Dialog(this);
        var layout = new StackPanel { Width = 266, Margin = new Thickness(8) };
        layout.Children.Add(DialogCaptions.Static(new TextBlock { Text = "Название папки", Margin = new Thickness(0, 3, 0, 8) }, TextBlock.TextProperty));
        input = new TextBox { MaxLength = 32767, Height = 20 };
        input.SetBinding(TextBox.TextProperty, new Binding(nameof(model.Name)) { Mode = BindingMode.TwoWay, UpdateSourceTrigger = UpdateSourceTrigger.PropertyChanged });
        input.SetBinding(IsEnabledProperty, new Binding(nameof(model.IsInputEnabled)));
        AutomationProperties.SetAutomationId(input, prefix + ".Name"); DialogCaptions.Name(input, "Название папки");
        layout.Children.Add(input);
        layout.Children.Add(DialogCaptions.Static(new TextBlock { Text = create ? "Название: не более 50 символов." : "Сохраняются первые 50 символов названия.", Foreground = InterfaceBrushes.DimGray, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) }, TextBlock.TextProperty));
        status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = InterfaceBrushes.DarkRed, Margin = new Thickness(0, 8, 0, 8) };
        CompletedDialogVisuals.BoundedText(status); status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status)));
        AutomationProperties.SetAutomationId(status, prefix + ".Status"); layout.Children.Add(status);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        save = new Button { Content = create ? "Создать" : "Сохранить", IsDefault = true, Width = 75, Height = 23, Margin = new Thickness(0, 0, 5, 0) };
        DesktopLanguagePresentation.Mark(save, ContentControl.ContentProperty); AutomationProperties.SetAutomationId(save, prefix + ".Save");
        save.Command = model.SaveCommand;
        var cancel = DialogCaptions.Static(new Button { Content = "Отмена", IsCancel = true, Width = 75, Height = 23 }, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(cancel, prefix + ".Cancel"); cancel.Click += (_, _) => Close();
        buttons.Children.Add(save); buttons.Children.Add(cancel); layout.Children.Add(buttons); Content = layout;
        model.PropertyChanged += ModelChanged;
        Loaded += (_, _) => { input.Focus(); input.SelectAll(); };
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (!closing && model.IsComplete) Close();
    }

    /// <summary>Используется кнопкой отмены и завершением владельца; освобождение срока жизни наблюдает выполняющуюся запись.</summary>
    internal Task FinishAsync() => model.DisposeAsync().AsTask();

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (allowClose) return;
        e.Cancel = true;
        if (closing) return;
        closing = true; IsEnabled = false;
        await FinishAsync(); model.PropertyChanged -= ModelChanged;
        // Dispose может завершиться синхронно. Ставим окончательный Close в очередь после выхода WPF из текущего обратного вызова Closing.
        await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
    }
}
