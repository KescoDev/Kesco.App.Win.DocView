using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственное представление удаления одного изображения и восстановления чтением с точной зафиксированной целью и удержанным неизвестным результатом.</summary>
/// <remarks>The standalone desktop captures its result before teardown. The borrowed ViewModel owns
/// confirmation/service tasks; Cancel cancels/joins them, never assumes rollback or deletes a physical file.</remarks>
internal sealed class DocumentImageDeletionWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentImageDeletionViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool allowClose;
    private Task? shutdown;
    internal DocumentImageDeletionWindow(DocumentImageDeletionViewModel model, ILoggerFactory logging, bool recovery)
    {
        this.model = model; logger = logging.CreateLogger<DocumentImageDeletionWindow>(); DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = recovery ? "Проверка удаления изображения" : "Удаление изображения";
        Width = 490; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; ShowInTaskbar = false; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.ImageDeletion.Window");
        var root = new StackPanel { Margin = new Thickness(12) }; Content = root;
        var capture = model.Request;
        root.Children.Add(new TextBlock { Text = $"Документ {capture.Original.Properties.DocumentId}, изображение {capture.ImageId}", Margin = new Thickness(0, 0, 0, 10) });
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap, MinHeight = 45 };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); AutomationProperties.SetAutomationId(status, "Save.ImageDeletion.Status"); root.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) }; root.Children.Add(actions);
        var remove = LegacyParityVisuals.ActionButton(new Button { Content = "Удалить", Command = model.DeleteCommand, Visibility = recovery ? Visibility.Collapsed : Visibility.Visible });
        var probe = LegacyParityVisuals.ActionButton(new Button { Content = "Проверить…", Command = model.RecoverCommand });
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Закрыть", IsDefault = true }); cancel.Click += (_, _) => Close();
        foreach (var entry in new[] { (remove, "Delete"), (probe, "Recover"), (cancel, "Cancel") })
        { entry.Item1.MinWidth = 85; entry.Item1.Padding = new Thickness(8, 4, 8, 4); entry.Item1.Margin = new Thickness(4, 0, 0, 0); AutomationProperties.SetAutomationId(entry.Item1, "Save.ImageDeletion." + entry.Item2); actions.Children.Add(entry.Item1); }
        Loaded += async (_, _) => { if (recovery) await model.RecoverCommand.ExecuteAsync(); };
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
    }
    internal Task ShowAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public Task CloseOwnedAsync()
    {
        if (shutdown is not null) return shutdown;
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); shutdown = completion.Task;
        _ = DrainAsync(completion); return completion.Task;
    }
    /// <summary>Завершает собственные команды, затем откладывает закрытие HWND до выхода из исходного события Closing WPF.</summary>
    private async Task DrainAsync(TaskCompletionSource completion)
    {
        try
        {
            await model.DisposeAsync();
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
            await closed.Task; completion.TrySetResult();
        }
        catch (Exception error) { shutdown = null; completion.TrySetException(error); }
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true;
        try { await CloseOwnedAsync(); }
        catch (Exception error) { try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Stand deletion close failed with {ExceptionType}", error.GetType().Name); } catch { } }
    }
}
