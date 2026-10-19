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

/// <summary>Собственное окно прежнего веб-выбора; cookie закрытия страницы предлагают идентификаторы через закрытый транспорт стандартных потоков.</summary>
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
    private Task? shutdown;
    private Exception? cleanupFailure;
    private readonly Func<string, ValueTask>? beforeClose;
    private Window? subscribedOwner;
    private bool ownerClosePending;
    private bool closing, allowClose;

    private WebSelectionWindow(WebSelectionSession session, WebSelectionEndpoint endpoint, ILogger logger)
        : this(session, endpoint, logger, null) { }

    // Explicit recording seam for owned lifecycle fixtures; normal production always uses real resources.
    internal WebSelectionWindow(WebSelectionSession session, WebSelectionEndpoint endpoint, ILogger logger,
        Func<string, ValueTask>? beforeClose)
    {
        this.session = session; this.endpoint = endpoint; this.logger = logger;
        this.beforeClose = beforeClose;
        LegacyParityVisuals.Dialog(this);
        Title = session.Context.Kind == Domain.LookupKind.Employee ? "Выбор сотрудников" : "Выбор лиц";
        DesktopLanguagePresentation.Mark(this, TitleProperty);
        Width = 820; Height = 620; MinWidth = 480; MinHeight = 320; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetAutomationId(this, "WebSelection.Window"); AutomationProperties.SetAutomationId(status, "WebSelection.Status");
        var root = new DockPanel(); var footer = new DockPanel(); DockPanel.SetDock(footer, Dock.Bottom); root.Children.Add(footer);
        var cancel = LegacyParityVisuals.ActionButton(new Button { Content = "Отмена", Width = 90, Margin = new Thickness(6), IsCancel = true });
        AutomationProperties.SetAutomationId(cancel, "WebSelection.Cancel"); DockPanel.SetDock(cancel, Dock.Right); footer.Children.Add(cancel); footer.Children.Add(status);
        cancel.Click += (_, _) => Close(); DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, "Загрузка страницы выбора…");
        browser = new(Path.Combine(AppContext.BaseDirectory, "LegacyBrowserHost", "DocView.Browser.LegacyHost.exe"), logger);
        browser.StateChanged += BrowserChanged; root.Children.Add(browser); Content = root;
        Closing += OnClosing;
        Loaded += (_, _) =>
        {
            if (subscribedOwner is null && Owner is { } owner)
            { subscribedOwner = owner; owner.Closing += OwnerClosing; }
        };
        Closed += (_, _) =>
        {
            if (subscribedOwner is { } owner) { owner.Closing -= OwnerClosing; subscribedOwner = null; }
            if (cleanupFailure is null) completion.TrySetResult();
            else { completion.TrySetException(cleanupFailure); _ = completion.Task.Exception; }
        };
    }

    /// <summary>Прикрепляет, затем открывает собственный браузер; любая частичная ошибка закрывает все полученные ресурсы до распространения.</summary>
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
            try { if (window is not null) await window.DisposeAsync(); else await endpoint.DisposeAsync(); }
            catch (Exception cleanup) { throw new AggregateException("Web selector opening and cleanup failed.", error, cleanup); }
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
        string? source = notice.State switch
        {
            BrowserState.Loaded => "Выберите значения на странице. Ожидание ограничено временем сессии.",
            BrowserState.Blocked => "Переход страницы заблокирован. Можно отменить выбор.",
            BrowserState.Failed or BrowserState.Closed => "Страница выбора недоступна. Можно отменить выбор.",
            _ => null
        };
        if (source is not null) DesktopLanguagePresentation.SetStatic(status, TextBlock.TextProperty, source);
    }
    /// <summary>Закрывает в Dispatcher владельца и ожидает фактическое завершение HWND и ресурсов, включая пользовательское закрытие.</summary>
    public async ValueTask DisposeAsync() { Dispatcher.VerifyAccess(); if (!closing) Close(); await completion.Task; }
    private void OwnerClosing(object? sender, CancelEventArgs args)
    {
        if (args.Cancel || allowClose || sender is not Window owner) return;
        args.Cancel = true;
        if (ownerClosePending) return;
        ownerClosePending = true;
        _ = ResumeOwnerCloseAsync(owner);
    }
    private async Task ResumeOwnerCloseAsync(Window owner)
    {
        try { await DisposeAsync(); await Dispatcher.InvokeAsync(() => { if (owner.IsVisible) owner.Close(); }); }
        catch (Exception error)
        { try { logger.LogWarning("Web selector owner close failed: {ExceptionType}", error.GetType().Name); } catch { } }
        finally { ownerClosePending = false; }
    }
    private void OnClosing(object? sender, CancelEventArgs args)
    {
        if (allowClose) return; args.Cancel = true; if (closing) return; closing = true; IsEnabled = false;
        // Ставим всё ожидание завершения в очередь вне Closing, включая случай синхронного завершения.
        // Одна задача владеет всеми ошибками; завершение публикуется только по фактическому Closed.
        shutdown = ObserveCloseAsync(Dispatcher.InvokeAsync(CloseCoreAsync).Task.Unwrap());
    }
    private async Task ObserveCloseAsync(Task drain)
    {
        try { await drain; }
        catch (Exception error)
        {
            completion.TrySetException(error); _ = completion.Task.Exception;
            try { logger.LogWarning("Web selector dispatcher drain failed: {ExceptionType}", error.GetType().Name); } catch { }
        }
    }
    private async Task CloseCoreAsync()
    {
        var failures = new List<Exception>();
        try
        {
            try { session.Cancel(); } catch (Exception error) { failures.Add(error); }
            try { lifetime.Cancel(); } catch (Exception error) { failures.Add(error); }
            browser.StateChanged -= BrowserChanged;
            try { if (beforeClose is not null) await beforeClose("browser"); } catch (Exception error) { failures.Add(error); }
            try { await browser.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
            try { if (beforeClose is not null) await beforeClose("startup"); } catch (Exception error) { failures.Add(error); }
            try { await startup; } catch (OperationCanceledException) { } catch (Exception error) { failures.Add(error); }
            try { if (beforeClose is not null) await beforeClose("endpoint"); } catch (Exception error) { failures.Add(error); }
            try { await endpoint.DisposeAsync(); } catch (Exception error) { failures.Add(error); }
        }
        finally
        {
            try { lifetime.Dispose(); } catch (Exception error) { failures.Add(error); }
            if (failures.Count > 0)
            {
                cleanupFailure = new AggregateException(failures);
                try { logger.LogWarning("Web selector cleanup failed in {Count} owned operations", failures.Count); } catch { }
            }
            try { allowClose = true; Close(); }
            catch (Exception error)
            {
                // Ошибка Dispatcher или закрытия должна наблюдаться DisposeAsync, не async-void.
                completion.TrySetException(cleanupFailure is null ? error : new AggregateException(cleanupFailure, error));
            }
        }
    }
}
