using System.Windows;

namespace DocView.Presentation.Wpf;

/// <summary>Адаптер интерфейса, закрывающий фактически показанное собственное окно при отмене переносимого запроса навигации.</summary>
/// <remarks>Called on the UI context. One event signal races the displayed/Closed task; no timer or blocked Dispatcher.
/// Cancellation awaits the window's own asynchronous resource drain before propagating. It neither terminates processes
/// nor treats responsive but still open windows as completed. Caller also closes in finally for exceptional paths.</remarks>
internal static class OwnedWindowRequest
{
    internal static async Task ObserveAsync(Window window, Task shown, CancellationToken token)
    {
        var cancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => cancellation.TrySetResult());
        await Task.WhenAny(shown, cancellation.Task);
        if (token.IsCancellationRequested)
        {
            if (window is IOwnedLookupWindow owned) await owned.CloseOwnedAsync(); else window.Close();
        }
        await shown; token.ThrowIfCancellationRequested();
    }
}
