using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Немодальное восстановление точной операции: проверка чтением и явно подтверждённое завершение являются разными командами.</summary>
/// <remarks>The stand root owns this view; the VM borrows its coordinator. Close cancels/joins prompts and
/// commands before actual Closed, so runtime teardown cannot outlive a borrowed service user. DIV-132 is
/// a new recovery UX; its compact composition does not claim a nonexistent legacy recovery dialog.</remarks>
internal sealed class DocumentSaveRecoveryWindow : Window, IOwnedLookupWindow
{
    private readonly DocumentSaveCompletionViewModel model;
    private readonly ILogger logger;
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock status;
    private Task? shutdown;
    private bool closing, allowClose;

    internal DocumentSaveRecoveryWindow(DocumentSaveCompletionViewModel model, ILoggerFactory logging)
    {
        this.model = model; logger = logging.CreateLogger<DocumentSaveRecoveryWindow>(); DataContext = model;
        LegacyParityVisuals.Dialog(this);
        Title = "Проверка сохранения"; Width = 620; Height = 400; MinWidth = 530; MinHeight = 300;
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = InterfaceBrushes.Control;
        AutomationProperties.SetAutomationId(this, "Save.Recovery.Window");
        var root = new DockPanel { Margin = new Thickness(16) }; Content = root;
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        DockPanel.SetDock(actions, Dock.Bottom); root.Children.Add(actions);
        Add("Проверить", "Refresh", model.RecoverCommand);
        Add("Завершить оставшиеся…", "Continue", model.ContinueCommand);
        var close = Add("Закрыть", "Close", null); close.Click += (_, _) => Close();
        var header = new StackPanel(); DockPanel.SetDock(header, Dock.Top); root.Children.Add(header);
        status = Label(nameof(model.Status), "Status"); header.Children.Add(status);
        header.Children.Add(Label(nameof(model.IdentityStatus), "Identities"));
        header.Children.Add(Label(nameof(model.ContentStatus), "Content"));
        header.Children.Add(Label(nameof(model.CapabilityStatus), "Capability"));
        var groups = new ListBox { Margin = new Thickness(0, 8, 0, 12) };
        groups.SetBinding(ItemsControl.ItemsSourceProperty, new Binding(nameof(model.Groups)));
        DialogCaptions.Name(groups, "Проверка сохранения");
        VirtualizingPanel.SetIsVirtualizing(groups, true); VirtualizingPanel.SetVirtualizationMode(groups, VirtualizationMode.Recycling);
        ScrollViewer.SetCanContentScroll(groups, true); AutomationProperties.SetAutomationId(groups, "Save.Recovery.Groups"); root.Children.Add(groups);
        PreviewKeyDown += (_, args) => { if (args.Key == Key.Escape) { args.Handled = true; Close(); } };
        Closed += (_, _) => closed.TrySetResult();
        Button Add(string caption, string id, AsyncUiCommand? command)
        {
            var button = LegacyParityVisuals.ActionButton(new Button { Content = caption, Command = command, Padding = new Thickness(10, 6, 10, 6), Margin = new Thickness(4) });
            AutomationProperties.SetAutomationId(button, "Save.Recovery." + id); actions.Children.Add(button); return button;
        }
        static TextBlock Label(string binding, string id)
        {
            var label = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            label.SetBinding(TextBlock.TextProperty, new Binding(binding)); AutomationProperties.SetAutomationId(label, "Save.Recovery." + id); return label;
        }
    }

    /// <summary>Открывается без действий и автоматического завершения, заканчивается после фактического Closed.</summary>
    internal Task ShowAsync() { Show(); return closed.Task; }
    /// <inheritdoc />
    public async Task CloseOwnedAsync()
    {
        Dispatcher.VerifyAccess(); if (closed.Task.IsCompleted) return;
        if (!closing) Close(); if (shutdown is not null) await shutdown;
        if (!allowClose) throw new InvalidOperationException("Recovery close was refused."); await closed.Task;
    }
    protected override async void OnClosing(CancelEventArgs args)
    {
        base.OnClosing(args); if (allowClose) return; args.Cancel = true; if (closing) return;
        closing = true; IsEnabled = false; shutdown = CloseCoreAsync(); await shutdown;
    }
    /// <summary>Дожидается собственных задач команд и предупреждений модели до разрешения закрыть HWND; ошибка допускает явный повтор.</summary>
    private async Task CloseCoreAsync()
    {
        try { await model.DisposeAsync(); await Dispatcher.InvokeAsync(() => { allowClose = true; Close(); }); }
        catch (Exception error)
        {
            try { logger.LogWarning(new EventId(2446, "SaveOwnedWindowCloseFailure"), error, "Recovery view close failed with {ExceptionType}", error.GetType().Name); } catch { }
            status.SetCurrentValue(TextBlock.TextProperty, "Не удалось закрыть проверку. Повторите закрытие.");
        }
        finally { if (!allowClose) { closing = false; IsEnabled = true; } }
    }
}
