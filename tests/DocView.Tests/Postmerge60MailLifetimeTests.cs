using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class Postmerge60MailLifetimeTests
{
    [Fact]
    public async Task ArchiveOutboxShutdownCancelsFakeSendAndDoesNotReplayUnconfirmedDelivery()
    {
        using var directory = new LoggingTests.TemporaryLogs();
        var transport = new WaitingTransport();
        var outbox = new FilePageCountMismatchOutbox(directory.Path, deliveryTransportFactory: () => transport);
        try
        {
            await outbox.EnqueueAsync(new(1, 2, 1, 100, Guid.NewGuid(), 50), default);
            await transport.Started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        finally { await outbox.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(8)); }
        Assert.True(transport.Cancelled);
        Assert.Equal(1, transport.Attempts);
        Assert.Single(Directory.GetFiles(Path.Combine(directory.Path, "Failed"), "*.json"));
        await using (var restarted = new FilePageCountMismatchOutbox(directory.Path, deliveryTransportFactory: () => transport)) { }
        Assert.Equal(1, transport.Attempts);
    }

    [Fact]
    public async Task RendererDoesNotDisposeCallerOwnedInjectedOutbox()
    {
        var outbox = new CallerOutbox();
        await using (var renderer = new ProcessPageRenderer("unused-no-worker-launched.exe", NullLogger<ProcessPageRenderer>.Instance,
            mismatchOutbox: outbox)) { }
        Assert.Equal(0, outbox.Disposals);
        await outbox.DisposeAsync();
        Assert.Equal(1, outbox.Disposals);
    }

    private sealed class WaitingTransport : IErrorEmailTransport
    {
        internal readonly TaskCompletionSource Started = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Attempts;
        internal bool Cancelled;
        public async Task SendAsync(ErrorEmailReport report, CancellationToken token)
        {
            Interlocked.Increment(ref Attempts); Started.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, token); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { Cancelled = true; throw; }
        }
    }
    private sealed class CallerOutbox : IPageCountMismatchOutbox, IAsyncDisposable
    {
        internal int Disposals;
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token) => Task.CompletedTask;
        public ValueTask DisposeAsync() { Disposals++; return ValueTask.CompletedTask; }
    }
}
