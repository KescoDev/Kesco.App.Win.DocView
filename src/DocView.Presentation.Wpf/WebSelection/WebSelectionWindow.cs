using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Browser.Wpf;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Owned modern web-selector window; the web page proposes IDs through HTTP or the private embedded bridge.</summary>
/// <remarks>WebSelectionWorkflow opens this View for one captured search draft. The Application controller owns
/// the finite session wait; this window owns its endpoint and native browser. Closing cancels selection immediately,
/// drains startup/browser/endpoint and actually closes the HWND before DisposeAsync completes. No modal message
/// pumping, arbitrary host object, SQL or production URL discovery occurs here. Missing production HTML remains deferred.</remarks>
internal sealed class WebSelectionWindow : Window, IAsyncDisposable
{
    private readonly WebSelectionSession session;
    private readonly WebSelectionEndpoint endpoint;
    private readonly NativeBrowserView browser;
    private readonly ILogger logger;
    private readonly CancellationTokenSource lifetime = new();
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TextBlock status = new() { Margin = new Thickness(6), TextWrapping = TextWrapping.Wrap };
    private Task startup = Task.CompletedTask;
    private bool closing, allowClose;

    private WebSelectionWindow(WebSelectionSession session, WebSelectionEndpoint endpoint, ILogger logger)
    {
        this.session = session; this.endpoint = endpoint; this.logger = logger;
        LegacyParityVisuals.Dialog(this);
        Title = session.Context.Kind == Domain.LookupKind.Employee ? "Выбор сотрудников" : "Выбор лиц";
        Width = 820; Height = 620; MinWidth = 480; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "WebSelection.Window"); AutomationProperties.SetAutomationId(status, "WebSelection.Status");
        var root = new DockPanel(); var footer = new DockPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", Width = 90, Margin = new Thickness(6), IsCancel = true });
        AutomationProperties.SetAutomationId(cancel, "WebSelection.Cancel"); DockPanel.SetDock(cancel, Dock.Right); footer.Children.Add(cancel); footer.Children.Add(status);
        cancel.Click += (_, _) => Close(); status.Text = "Загрузка страницы выбора…";
        browser = new(Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"), logger);
        browser.StateChanged += BrowserChanged; root.Children.Add(browser); Content = root;
        Closing += OnClosing; Closed += (_, _) => completion.TrySetResult();
    }

    /// <summary>Attaches then opens the owned browser; any partial failure closes all acquired resources before propagating.</summary>
    internal static async Task<IAsyncDisposable> OpenAsync(Window owner, WebSelectionSession session, WebSelectionEndpoint endpoint,
        Uri address, IReadOnlySet<string> origins, BrowserLookupIntent intent, ILogger logger, CancellationToken token)
    {
        WebSelectionWindow? window = null;
        try
        {
            token.ThrowIfCancellationRequested(); window = new(session, endpoint, logger) { Owner = owner }; window.Show();
            window.startup = window.StartAsync(address, origins, intent, token); await window.startup; token.ThrowIfCancellationRequested();
            if (window.closing) throw new OperationCanceledException("Selector closed during startup.");
            return window;
        }
        catch (Exception error)
        {
            logger.LogWarning("Web selector opening failed: {ExceptionType} ({HResult})", error.GetType().Name, error.HResult);
            if (window is not null) await window.DisposeAsync(); else await endpoint.DisposeAsync();
            throw;
        }
    }
    private async Task StartAsync(Uri address, IReadOnlySet<string> origins, BrowserLookupIntent intent, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token);
        await browser.ShowAsync(address, origins, endpoint, linked.Token, intent);
    }
    private void BrowserChanged(object? sender, BrowserNotice notice)
    {
        if (closing) return;
        status.Text = notice.State switch
        {
            BrowserState.Loaded => "Выберите значения на странице. Ожидание ограничено временем сессии.",
            BrowserState.Blocked => "Переход страницы заблокирован. Можно отменить выбор.",
            BrowserState.Failed or BrowserState.Closed => "Страница выбора недоступна. Можно отменить выбор.",
            _ => status.Text
        };
    }
    /// <summary>Closes on the owning Dispatcher and waits for actual HWND/resource completion, including user-initiated closure.</summary>
    public async ValueTask DisposeAsync() { Dispatcher.VerifyAccess(); if (!closing) Close(); await completion.Task; }
    private async void OnClosing(object? sender, CancelEventArgs args)
    {
        if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        session.Cancel(); lifetime.Cancel(); browser.StateChanged -= BrowserChanged;
        var failures = new List<Exception>();
        try
        {
            try { await browser.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            try { await startup; } catch (OperationCanceledException) { } catch (Exception error) { failures.Add(error); }
            try { await endpoint.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
        }
        finally
        {
            lifetime.Dispose();
            if (failures.Count > 0)
            { logger.LogWarning("Web selector cleanup failed in {Count} owned operations", failures.Count); completion.TrySetException(new AggregateException(failures)); }
            allowClose = true; Close();
        }
    }
}
