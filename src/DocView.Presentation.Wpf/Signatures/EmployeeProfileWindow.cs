using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Browser.Contracts;
using DocView.Presentation.Core;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Собственная страница профиля; изменения учётной записи и навигация автоматически не выполняются.</summary>
internal sealed class EmployeeProfileWindow : Window, IOwnedLookupWindow
{
    private readonly ElectronicFormDisplay display;
    private readonly ContentControl surface = new();
    private readonly DatabaseWaitCursor.PanelRegistration browserWait;
    private readonly TextBlock status = new() { Margin = new Thickness(4), TextWrapping = TextWrapping.Wrap };
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task startup = Task.CompletedTask;
    private Task? shutdown;
    private bool allowClose;
    internal Task Completion => completion.Task;
    internal EmployeeProfileWindow(Uri address, int employeeId, ILogger logger)
    {
        Title = "Сотрудник №" + employeeId; Width = 760; Height = 560; MinWidth = 360; MinHeight = 240;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "Signatures.EmployeeProfile");
        var layout = new DockPanel(); DockPanel.SetDock(status, Dock.Bottom); layout.Children.Add(status); layout.Children.Add(surface); Content = layout;
        browserWait = DatabaseWaitCursor.RegisterPanel(surface, "Browser");
        display = new(surface, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"),
            new HashSet<string> { BrowserOrigins.Origin(address) }, logger);
        display.StateChanged += state => { if (!allowClose && state == ElectronicFormDisplayState.Failed) status.Text = "Карточка недоступна. Закройте окно и повторите открытие."; };
        Loaded += (_, _) => startup = LoadAsync();
        Closed += (_, _) => completion.TrySetResult();
        async Task LoadAsync()
        {
            browserWait.SetLoading(true); status.Text = "Загрузка карточки сотрудника…";
            try { await display.ShowDocumentAsync(address, lifetime.Token); status.Text = ""; }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
            catch (Exception error) { logger.LogWarning(error, "Employee profile navigation failed for {EmployeeId}", employeeId); status.Text = "Не удалось открыть карточку сотрудника."; }
            finally { browserWait.SetLoading(false); }
        }
    }
    protected override void OnClosing(CancelEventArgs args)
    {
        if (!allowClose) { args.Cancel = true; shutdown ??= StopAsync(); }
        base.OnClosing(args);
    }
    public Task CloseOwnedAsync() => shutdown ??= StopAsync();
    private async Task StopAsync()
    {
        lifetime.Cancel();
        await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background);
        try { await startup; await display.ClearAsync(CancellationToken.None); }
        finally { browserWait.Dispose(); lifetime.Dispose(); allowClose = true; Close(); }
    }
    internal static async Task ShowAsync(Window owner, Uri address, int employeeId, ILogger logger, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var window = new EmployeeProfileWindow(address, employeeId, logger) { Owner = owner };
        try { window.Show(); await OwnedWindowRequest.ObserveAsync(window, window.Completion, token); }
        finally { await window.CloseOwnedAsync(); }
    }
}
