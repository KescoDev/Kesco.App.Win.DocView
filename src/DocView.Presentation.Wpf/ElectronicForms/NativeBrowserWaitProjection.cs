using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using DocView.Browser.Wpf;

namespace DocView.Presentation.Wpf;

/// <summary>Projects the sole shared cursor writer into an owned foreign HWND; never owns/reset global busy counts.</summary>
internal sealed class NativeBrowserWaitProjection : IDisposable
{
    private readonly NativeBrowserView browser;
    private readonly IDisposable database;
    private DispatcherOperation? pending;
    private bool disposed;
    internal NativeBrowserWaitProjection(NativeBrowserView browser)
    {
        this.browser = browser;
        // B coordinator is registered at startup before any view: its acknowledged change applies first.
        database = DatabaseActivity.ObserveChanges(_ => RefreshAsync());
        DesktopPageLoadObservation.Changed += Changed;
        browser.SetDesktopWait(Mouse.OverrideCursor == Cursors.Wait);
    }
    private void Changed() { _ = RefreshAsync(); }
    private Task RefreshAsync()
    {
        if (browser.Dispatcher.HasShutdownStarted || browser.Dispatcher.HasShutdownFinished) return Task.CompletedTask;
        // PageEnd is queued by the borrowed B lease before this diagnostic scope leaves.
        return browser.Dispatcher.InvokeAsync(() =>
        {
            if (disposed || pending is { Status: DispatcherOperationStatus.Pending }) return;
            pending = browser.Dispatcher.InvokeAsync(() =>
            {
                pending = null;
                if (!disposed) browser.SetDesktopWait(Mouse.OverrideCursor == Cursors.Wait);
            }, DispatcherPriority.Background);
        }, DispatcherPriority.Background).Task;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        DesktopPageLoadObservation.Changed -= Changed; database.Dispose(); pending?.Abort(); pending = null;
    }
}
