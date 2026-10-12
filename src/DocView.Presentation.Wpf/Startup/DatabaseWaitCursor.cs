using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;

namespace DocView.Presentation.Wpf;

/// <summary>One dispatcher-owned wait cursor covering all WPF windows, with nested/parallel database ownership.</summary>
internal sealed class DatabaseWaitCursor : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly IDisposable subscription;
    private Cursor? previous;
    private bool owned, disposed;
    internal DatabaseWaitCursor(Dispatcher dispatcher)
    {
        this.dispatcher = dispatcher;
        subscription = DatabaseActivity.Observe(ChangedAsync);
        Apply();
    }
    private Task ChangedAsync(bool entering)
    {
        if (dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return Task.CompletedTask;
        // Entry is acknowledged before connection opening. Deferred release coalesces consecutive DB steps;
        // it always reads the current count, so an old completion cannot release a newer request's cursor.
        return dispatcher.InvokeAsync(Apply, entering ? DispatcherPriority.Send : DispatcherPriority.ContextIdle).Task;
    }
    private void Apply()
    {
        if (disposed) return;
        if (DatabaseActivity.ActiveCount > 0)
        {
            if (!owned) { previous = Mouse.OverrideCursor; owned = true; }
            Mouse.OverrideCursor = Cursors.Wait;
        }
        else Restore();
    }
    private void Restore()
    {
        if (!owned) return;
        if (Mouse.OverrideCursor == Cursors.Wait) Mouse.OverrideCursor = previous;
        previous = null; owned = false;
    }
    public void Dispose()
    {
        dispatcher.VerifyAccess();
        if (disposed) return;
        disposed = true; subscription.Dispose(); Restore();
    }
}
