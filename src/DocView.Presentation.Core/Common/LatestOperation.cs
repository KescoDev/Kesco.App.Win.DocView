namespace DocView.Presentation.Core;

/// <summary>Owns one active load and cancels superseded requests; a stale completion can never update presentation state.</summary>
/// <remarks>
/// Used separately for navigation, metadata and image preview. The gate bounds adapter concurrency to one per slot.
/// New requests cancel the preceding queued/active request; providers that ignore cancellation still
/// cannot overwrite a newer selection. RunAsync captures the caller's context for callbacks.
/// Callers await every returned Task. Disposal cancels and waits for the active operation before closing.
/// </remarks>
public sealed class LatestOperation : IAsyncDisposable
{
    // Protects revision/current-source ownership across completion and replacement.
    private readonly object sync = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private CancellationTokenSource? current;
    private long revision;
    private bool closed;

    /// <summary>Cancels the current operation and invalidates even a cancellation-ignoring provider's result.</summary>
    public void Cancel()
    {
        lock (sync) { revision++; current?.Cancel(); }
    }

    /// <summary>Invalidates and observes the active provider without closing the slot, so a refused leave can resume.</summary>
    public async Task CancelAndDrainAsync(CancellationToken token = default)
    {
        Cancel();
        await gate.WaitAsync(token);
        gate.Release();
    }

    /// <summary>Runs a request and reports only its still-current outcome; optional owner-phase cancellation also invalidates late results without reporting an error.</summary>
    public async Task RunAsync<T>(Func<CancellationToken, Task<T>> load, Action<T> apply,
        Action<Exception> failed, Action<bool> busy, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource source;
        long version;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            current?.Cancel();
            source = current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            version = ++revision;
        }
        using (source)
        {
            bool acquired = false;
            busy(true);
            try
            {
                await gate.WaitAsync(source.Token);
                acquired = true;
                source.Token.ThrowIfCancellationRequested();
                var result = await load(source.Token);
                lock (sync) { if (!closed && version == revision && !source.IsCancellationRequested) apply(result); }
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { }
            catch (Exception error) { lock (sync) { if (!closed && version == revision) failed(error); } }
            finally
            {
                if (acquired) gate.Release();
                lock (sync)
                {
                    if (ReferenceEquals(current, source)) { current = null; busy(false); }
                }
            }
        }
    }

    /// <summary>Rejects new requests, invalidates completions and waits asynchronously for the active provider to finish.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (sync) { if (closed) return; closed = true; revision++; current?.Cancel(); }
        await gate.WaitAsync();
        gate.Release();
        // No WaitHandle is allocated. Keep the managed gate valid for already-cancelled queued continuations.
    }
}
