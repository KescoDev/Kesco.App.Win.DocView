using System.Runtime.ExceptionServices;

namespace DocView.Presentation.Core;

/// <summary>Closes an existing child after its pending finish, without missing a Closed event during that finish.</summary>
/// <remarks>The adapter subscribes to Closed at child creation, before invoking FinishAndCloseAsync.
/// Presentation-context calls share one finish. A child already closed is never closed again.
/// Optional reconciliation releases the caller's editor state once after actual Closed, even when finish failed.</remarks>
public sealed class OwnedChildWindowClosure(Func<Task> finish, Action close, Func<Task>? reconcile = null)
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? finishing;

    /// <summary>Actual framework Closed; this is independent of the child's pending finish.</summary>
    public Task Closed => closed.Task;

    /// <summary>Called by the adapter's early, synchronous Closed subscription.</summary>
    public void NotifyClosed() => closed.TrySetResult();

    /// <summary>One finish followed by actual close when needed, including the finish's failure outcome.</summary>
    public Task FinishAndCloseAsync() => finishing ??= FinishCoreAsync();

    private async Task FinishCoreAsync()
    {
        Exception? failure = null;
        try { await finish(); } catch (Exception error) { failure = error; }
        if (!closed.Task.IsCompleted) close();
        await closed.Task;
        try { if (reconcile is not null) await reconcile(); }
        catch (Exception error)
        {
            if (failure is null) failure = error;
            else if (!ReferenceEquals(failure, error)) failure = new AggregateException(failure, error);
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
