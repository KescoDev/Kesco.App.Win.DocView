using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Исходный SaveChanges подтверждённого подмножества: сохранить или не сохранять, вложенное открытие копии и OK/Cancel.</summary>
/// <remarks>The desktop root owns the finite modeless interaction. Actual second outcomes stay separate
/// from the first completed save; explicit read-only recovery is shown after an uncertain second submit.
/// Closing cancels/joins the VM but never discards the retained remainder.</remarks>
internal sealed class DocumentSaveRemainderWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentSaveRemainderViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly RadioButton save, discard;
    private readonly CheckBox copy;
    private readonly TextBlock status;
    private readonly Button recover, completeSecond, cancel;
    private Task? shutdown;
    private bool closing, allowClose, changing;
    internal bool Resolved => model.Resolved;

    internal DocumentSaveRemainderWindow(DocumentSaveRemainderViewModel model, ILoggerFactory logging)
    {
        this.model = model; logger = logging.CreateLogger<DocumentSaveRemainderWindow>(); DataContext = model;
        Title = "Удалить сохранённые страницы из исходного документа?";         DesktopLanguagePresentation.Mark(this, Window.TitleProperty);         Width = 570; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Remainder.Window");
        var root = new StackPanel { Margin = new Thickness(16) }; Content = root;
        save = new() { Content = "Сохранить остаток в исходном документе", GroupName = "Remainder", Margin = new Thickness(0, 4, 0, 8) };
        discard = new() { Content = "Не изменять исходный документ", GroupName = "Remainder", Margin = new Thickness(0, 4, 0, 8) };
        copy = new() { Content = "Открыть остаток в отдельном окне", Margin = new Thickness(24, 0, 0, 12) };
        DesktopLanguagePresentation.Mark(save, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(discard, ContentControl.ContentProperty);
        DesktopLanguagePresentation.Mark(copy, ContentControl.ContentProperty);
        AutomationProperties.SetAutomationId(save, "Save.Remainder.Save"); AutomationProperties.SetAutomationId(discard, "Save.Remainder.Discard"); AutomationProperties.SetAutomationId(copy, "Save.Remainder.Copy");
        root.Children.Add(save); root.Children.Add(discard); root.Children.Add(copy);
        status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 12) };
        status.SetBinding(TextBlock.TextProperty, new Binding(nameof(model.Status))); AutomationProperties.SetAutomationId(status, "Save.Remainder.Status"); root.Children.Add(status);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; root.Children.Add(actions);
        recover = Add("Проверить сохранение", "Recover", model.RecoverCommand);
        completeSecond = Add("Завершить сохранение", "Complete", model.CompleteSecondCommand);
        Add("OK", "Accept", model.ApplyCommand).IsDefault = true;
        cancel = Add("Отмена", "Cancel", null); cancel.Click += (_, _) => Close();
        save.Checked += (_, _) => { if (!changing) model.Choose(DocumentSaveRemainderChoice.Save); };
        discard.Checked += (_, _) => { if (!changing) model.Choose(DocumentSaveRemainderChoice.DontSave); };
        copy.Checked += (_, _) => { if (!changing) model.ChooseOpenCopy(true); };
        copy.Unchecked += (_, _) => { if (!changing) model.ChooseOpenCopy(false); };
        model.PropertyChanged += Changed; Changed(null, new(null));
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
        Button Add(string caption, string id, AsyncUiCommand? command)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, Command = command, MinWidth = 80, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(4) });
            AutomationProperties.SetAutomationId(button, "Save.Remainder." + id); actions.Children.Add(button); return button;
        }
    }
    private void Changed(object? sender, PropertyChangedEventArgs args)
    {
        changing = true;
        try
        {
            save.IsChecked = model.Choice == DocumentSaveRemainderChoice.Save; discard.IsChecked = !save.IsChecked;
            save.IsEnabled = model.CanChoose && model.CanSave; discard.IsEnabled = model.CanChoose;
            copy.IsEnabled = model.CanChoose && model.Choice == DocumentSaveRemainderChoice.DontSave && model.CanOpenCopy;
            copy.IsChecked = model.OpenCopy;
            recover.Visibility = model.SecondSubmitted && !model.Resolved ? Visibility.Visible : Visibility.Collapsed;
            completeSecond.Visibility = model.SecondSubmitted && !model.Resolved && model.SecondResult is { IsComplete: false } ? Visibility.Visible : Visibility.Collapsed;
            DesktopLanguagePresentation.SetStatic(cancel, ContentControl.ContentProperty, model.Resolved ? "Закрыть" : "Отмена");
        }
        finally { changing = false; }
    }
    /// <summary>Показывает и читает точное первое подтверждение; задача фактического Closed принадлежит вызывающей стороне.</summary>
    internal async Task ShowAsync() { Show(); await model.LoadCommand.ExecuteAsync(); await closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        Dispatcher.VerifyAccess(); if (closed.Task.IsCompleted) return;
        if (!closing) Close(); if (shutdown is not null) await shutdown;
        if (!allowClose) throw new InvalidOperationException("Remainder close was refused."); await closed.Task;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; shutdown = DrainAsync(); await shutdown;
    }
    private async Task DrainAsync()
    {
        try
        {
            await model.DisposeAsync(); model.PropertyChanged -= Changed;
            await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); });
        }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Remainder view close failed with {ExceptionType}", error.GetType().Name); } catch { }
            status.SetCurrentValue(TextBlock.TextProperty, "Не удалось закрыть обработку остатка. Повторите закрытие.");
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
