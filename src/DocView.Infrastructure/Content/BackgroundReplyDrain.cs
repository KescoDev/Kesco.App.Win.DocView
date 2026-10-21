namespace DocView.Infrastructure;

/// <summary>Bounds an obsolete background response drain without softening authority or deadline cancellation.</summary>
internal sealed class BackgroundReplyDrain : IDisposable
{
    internal static readonly TimeSpan MaximumGrace = TimeSpan.FromMilliseconds(50);
    private readonly CancellationToken supersession;
    private readonly bool allowed;
    private readonly CancellationTokenSource request;
    private readonly CancellationTokenSource transport;
    private CancellationTokenRegistration registration;
    private bool dispatched;

    internal BackgroundReplyDrain(CancellationToken required, CancellationToken supersession, bool allowed)
    {
        this.supersession = supersession; this.allowed = allowed && supersession.CanBeCanceled;
        request = CancellationTokenSource.CreateLinkedTokenSource(required, supersession);
        transport = CancellationTokenSource.CreateLinkedTokenSource(required);
    }

    internal CancellationToken RequestToken => request.Token;
    internal CancellationToken TransportToken => dispatched && allowed ? transport.Token : request.Token;
    internal bool DrainCanceled => dispatched && allowed && transport.IsCancellationRequested;

    /// <summary>Called only after the complete request has been flushed, before the first response read.</summary>
    internal void RequestFlushed()
    {
        dispatched = true;
        if (allowed)
            registration = supersession.UnsafeRegister(static state =>
                ((BackgroundReplyDrain)state!).transport.CancelAfter(MaximumGrace), this);
    }

    public void Dispose()
    {
        registration.Dispose();
        transport.Dispose(); request.Dispose();
    }
}
