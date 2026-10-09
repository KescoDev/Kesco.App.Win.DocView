using System.Windows;

namespace DocView.Presentation.Wpf;

/// <summary>User interaction has no artificial deadline; requested cancellation/close has a finite owned drain.</summary>
internal static class OwnedEditorOutputWindow
{
    internal static async Task ObserveAsync(Window window, Task closed, CancellationToken token)
    {
        var cancellation = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var registration = token.Register(() => cancellation.TrySetResult());
        await Task.WhenAny(closed, cancellation.Task);
        if (token.IsCancellationRequested) await CloseAsync(window, closed);
        await closed; token.ThrowIfCancellationRequested();
    }
    internal static async Task CloseAsync(Window window, Task closed)
    {
        if (closed.IsCompleted) { await closed; return; }
        window.Close(); await closed.WaitAsync(TimeSpan.FromMinutes(6));
    }
}
