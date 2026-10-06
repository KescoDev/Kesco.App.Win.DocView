namespace DocView.Infrastructure;

/// <summary>One-shot transfer of a finished async read handle and the existing source owner's independent reader hold.</summary>
/// <remarks>Created only by the sealed B13 provider; future infrastructure bridge passes the constructor callback
/// its handle/length/release function without a path, reflection, a second store or a reference to B14 contracts.
/// Before transfer this object owns stream/hold and observed cancellation cleanup; after transfer the consumer owns
/// stream close and invokes the hold callback separately. Dispose after transfer never closes a consumer's handle.
/// Failure retries only unreleased steps; no source or published target is deleted here.</remarks>
internal sealed class FinishedDocumentSaveArtifactBorrow : IAsyncDisposable
{
    private readonly FileStream stream;
    private readonly Func<CancellationToken, ValueTask> releaseHold;
    private readonly CancellationToken[] cancellation;
    // Protects atomic transfer versus cancellation/dispose and the one observed pre-transfer cleanup task.
    private readonly object stateSync = new();
    // Serializes independent hold release/retry, including release attempted by pre-transfer cleanup.
    private readonly SemaphoreSlim holdGate = new(1, 1);
    private readonly List<CancellationTokenRegistration> registrations = [];
    private Task? cleanup;
    private bool transferred, constructing, streamReleased, holdReleased, cleanupFailureObserved;

    /// <summary>Completed exact byte length captured by the provider under its seal; reading it performs no I/O.</summary>
    internal long Length { get; }

    /// <summary>Accepts ownership only after validating the scalar handle contract; caller retains resources on constructor failure.</summary>
    internal FinishedDocumentSaveArtifactBorrow(FileStream stream, long length,
        Func<CancellationToken, ValueTask> releaseHold, CancellationToken[] cancellation)
    {
        ArgumentNullException.ThrowIfNull(stream); ArgumentNullException.ThrowIfNull(releaseHold); ArgumentNullException.ThrowIfNull(cancellation);
        if (!stream.IsAsync || !stream.CanRead || stream.CanWrite || !stream.CanSeek || length <= 0)
            throw new ArgumentException("A finished async read-only handle is required.");
        this.stream = stream; this.releaseHold = releaseHold; this.cancellation = cancellation.ToArray(); Length = length;
        lock (stateSync)
            foreach (var token in this.cancellation)
                if (token.CanBeCanceled) registrations.Add(token.UnsafeRegister(static state =>
                {
                    var owner = (FinishedDocumentSaveArtifactBorrow)state!;
                    lock (owner.stateSync) { if (!owner.transferred && !owner.constructing) owner.BeginCleanupUnderLock(); }
                }, this));
    }

    /// <summary>Atomically passes handle, exact length and hold-release callback to one trusted synchronous constructor.</summary>
    /// <remarks>Callback must be short, perform no I/O/await and not call this owner recursively. Its failure/null
    /// transfers nothing: caller must await DisposeAsync. Successful consumer owns the handle; this wrapper's Dispose
    /// becomes a no-op. Cancellation before the commit point refuses transfer and starts owned cleanup.</remarks>
    internal T Transfer<T>(Func<FileStream, long, Func<CancellationToken, ValueTask>, T> construct) where T : class
    {
        ArgumentNullException.ThrowIfNull(construct);
        lock (stateSync)
        {
            if (transferred || constructing || cleanup is not null) throw new InvalidOperationException("Finished artifact transfer is unavailable.");
            var cancelled = cancellation.FirstOrDefault(token => token.IsCancellationRequested);
            if (cancelled.IsCancellationRequested) { BeginCleanupUnderLock(); throw new OperationCanceledException(cancelled); }
            constructing = true;
            try
            {
                T consumer;
                try { consumer = construct(stream, Length, ReleaseTransferredHoldAsync) ?? throw new InvalidOperationException(); }
                catch { throw new InvalidOperationException("Finished artifact consumer construction did not complete."); }
                // Cancellation/dispose cannot interleave while this short constructor commits ownership.
                transferred = true; ForgetRegistrationsUnderLock(); return consumer;
            }
            finally
            {
                constructing = false;
                if (!transferred && cancellation.Any(token => token.IsCancellationRequested)) BeginCleanupUnderLock();
            }
        }
    }

    /// <summary>Observes pre-transfer cancellation/cleanup or retries its failed independent steps; never reclaims a transferred stream.</summary>
    public ValueTask DisposeAsync()
    {
        lock (stateSync)
        {
            if (constructing) throw new InvalidOperationException("Cannot close during the transfer constructor.");
            return transferred ? ValueTask.CompletedTask : ObserveCleanupAsync(BeginCleanupUnderLock(allowRetry: true));
        }
    }

    /// <summary>Starts at most one observed close attempt; a failed attempt remains retryable on this same owner.</summary>
    private Task BeginCleanupUnderLock(bool allowRetry = false)
    {
        if (cleanup is null || allowRetry && cleanup.IsFaulted && cleanupFailureObserved)
        {
            cleanupFailureObserved = false; cleanup = Task.Run(CleanupBeforeTransferAsync);
        }
        return cleanup;
    }

    /// <summary>Surfaces a failed automatic close before allowing a subsequent explicit retry; cancellation callbacks never hide it by retrying.</summary>
    private async ValueTask ObserveCleanupAsync(Task attempt)
    {
        try { await attempt.ConfigureAwait(false); }
        catch
        {
            lock (stateSync) { if (ReferenceEquals(cleanup, attempt)) cleanupFailureObserved = true; }
            throw;
        }
    }

    /// <summary>Drains registration ownership and attempts stream/hold release independently, preserving failures for explicit retry.</summary>
    private async Task CleanupBeforeTransferAsync()
    {
        lock (stateSync) ForgetRegistrationsUnderLock();
        bool failed = false;
        if (!streamReleased)
        {
            try { await stream.DisposeAsync().ConfigureAwait(false); streamReleased = true; }
            catch { failed = true; }
        }
        try { await ReleaseOwnerHoldAsync(CancellationToken.None).ConfigureAwait(false); }
        catch { failed = true; }
        if (failed) throw new IOException("Finished artifact cleanup is incomplete; retain this owner and retry release.");
    }

    /// <summary>Releases only the existing owner hold, once; the consumer independently closes its own stream.</summary>
    /// <remarks>No filesystem I/O or delete. Cancellation refuses this release attempt without losing the callback;
    /// a later explicit call retries. Consumer must not release its hold while still needing the source lifetime.</remarks>
    private async ValueTask ReleaseOwnerHoldAsync(CancellationToken token)
    {
        await holdGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (holdReleased) return;
            try { await releaseHold(token).ConfigureAwait(false); holdReleased = true; }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch { throw new IOException("Finished artifact owner hold was not released."); }
        }
        finally { holdGate.Release(); }
    }

    /// <summary>Refuses callbacks captured from a failed/in-progress constructor; only successful transfer grants consumer release ownership.</summary>
    private ValueTask ReleaseTransferredHoldAsync(CancellationToken token)
    {
        lock (stateSync)
            if (!transferred) throw new InvalidOperationException("Finished artifact owner hold has not transferred.");
        return ReleaseOwnerHoldAsync(token);
    }

    /// <summary>Unregisters without synchronously waiting for a cancellation callback; a racing callback observes committed state.</summary>
    private void ForgetRegistrationsUnderLock()
    {
        foreach (var registration in registrations) registration.Unregister();
        registrations.Clear();
    }
}
