namespace DocView.Presentation.Core;

/// <summary>Owns one search-window drain; cleanup completion never substitutes for the actual Closed event.</summary>
/// <remarks>All calls use the presentation context. The View supplies a dispatcher queue that must defer its
/// callback until the current closing callback has returned. This service has no UI-framework dependencies.
/// Repeated close/owner-close share one drain. Cleanup failures are observed by Completion only after Closed.</remarks>
public sealed class SearchWindowShutdown(Func<Task> cleanup, Action<Action> enqueue, Action close)
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? failure;
    private bool allowClose, actuallyClosed, drained;
    /// <summary>Once true, the View rejects input and starts no new owned work.</summary>
    public bool IsClosing { get; private set; }
    /// <summary>Actual closure and the outcome of the one owned drain.</summary>
    public Task Completion => completion.Task;
    /// <summary>Observed drain/scheduling task; retained for shutdown diagnostics and deterministic tests.</summary>
    public Task Drain { get; private set; } = Task.CompletedTask;
    /// <summary>Returns whether the current framework close may proceed; the first request always cancels it.</summary>
    public bool RequestClose()
    {
        if (allowClose) return true;
        if (!IsClosing) { IsClosing = true; Drain = DrainAsync(); }
        return false;
    }
    private async Task DrainAsync()
    {
        try { await cleanup(); }
        catch (Exception error) { failure = error; }
        drained = true;
        if (actuallyClosed) { Complete(); return; }
        // Queue even when cleanup finished synchronously: Close inside OnClosing is rejected by WPF.
        enqueue(() => { allowClose = true; if (!actuallyClosed) close(); });
    }
    /// <summary>Called only by the actual framework Closed event, after the queued final close is permitted.</summary>
    public void NotifyClosed()
    {
        actuallyClosed = true;
        // Some frameworks close owned windows without a cancellable Closing callback.
        // Still drain once and keep the owner's completion pending until that cleanup has finished.
        if (!IsClosing) { IsClosing = true; Drain = DrainAsync(); }
        if (drained) Complete();
    }
    private void Complete()
    {
        if (failure is null) completion.TrySetResult();
        else completion.TrySetException(failure);
    }
    /// <summary>Attempts every independent owned cleanup in order and reports all failures after all attempts.</summary>
    public static async Task DrainAllAsync(params Func<Task>[] operations)
    {
        var failures = new List<Exception>();
        foreach (var operation in operations)
        {
            try { await operation(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count > 0) throw new AggregateException(failures);
    }
}
