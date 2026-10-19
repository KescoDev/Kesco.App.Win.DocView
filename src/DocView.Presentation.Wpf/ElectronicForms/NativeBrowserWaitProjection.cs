using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using DocView.Browser.Wpf;

namespace DocView.Presentation.Wpf;

/// <summary>Передаёт состояние единственного общего владельца курсора собственному внешнему HWND; общими счётчиками занятости не владеет и не сбрасывает.</summary>
internal sealed class NativeBrowserWaitProjection : IDisposable
{
    private readonly NativeBrowserView browser;
    private Guid? panel;
    private DispatcherOperation? pending;
    private bool disposed;
    internal NativeBrowserWaitProjection(NativeBrowserView browser)
    {
        this.browser = browser;
        panel = DatabaseWaitCursor.FindPanel(browser);
        browser.Loaded += Loaded;
        DatabaseWaitCursor.PanelChanged += Changed;
        browser.SetDesktopWait(DatabaseWaitCursor.IsPanelWaiting(panel, browser.Dispatcher));
    }
    private void Changed(Guid owner, bool waiting) { if (owner == panel) _ = RefreshAsync(); }
    private void Loaded(object sender, System.Windows.RoutedEventArgs args)
    {
        if (disposed) return;
        panel = DatabaseWaitCursor.FindPanel(browser);
        browser.SetDesktopWait(DatabaseWaitCursor.IsPanelWaiting(panel, browser.Dispatcher));
    }
    private Task RefreshAsync()
    {
        if (browser.Dispatcher.HasShutdownStarted || browser.Dispatcher.HasShutdownFinished) return Task.CompletedTask;
        // PageEnd ставится в очередь заимствованной арендой до выхода из этой диагностической области.
        return browser.Dispatcher.InvokeAsync(() =>
        {
            if (disposed || pending is { Status: DispatcherOperationStatus.Pending }) return;
            pending = browser.Dispatcher.InvokeAsync(() =>
            {
                pending = null;
                if (!disposed) browser.SetDesktopWait(DatabaseWaitCursor.IsPanelWaiting(panel, browser.Dispatcher));
            }, DispatcherPriority.Background);
        }, DispatcherPriority.Background).Task;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        DatabaseWaitCursor.PanelChanged -= Changed; browser.Loaded -= Loaded; pending?.Abort(); pending = null;
        browser.SetDesktopWait(false);
    }
}
