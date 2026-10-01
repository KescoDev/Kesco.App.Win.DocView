using System.Collections.Concurrent;
using System.Net;
using System.Text;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class NotificationTests
{
    [Theory]
    [InlineData("11|0", DatabaseNotificationKind.WorkRefresh, 0, 0, 0)]
    [InlineData("11|2|0|123", DatabaseNotificationKind.NewMessage, 2, 0, 123)]
    [InlineData("11|2|-1|123|r|0", DatabaseNotificationKind.ReadState, 2, -1, 123)]
    [InlineData("11|2|4|123|+d|r|1", DatabaseNotificationKind.WorkPlacement, 2, 4, 123)]
    [InlineData("11|2|4|-123|-d", DatabaseNotificationKind.WorkPlacement, 2, 4, 123)]
    [InlineData("11|2|-4|0|-f", DatabaseNotificationKind.FolderStructure, 2, 4, 0)]
    [InlineData("11|2|4|0|+f", DatabaseNotificationKind.FolderStructure, 2, 4, 0)]
    [InlineData("14|123DELTPS", DatabaseNotificationKind.Document, 0, 0, 123)]
    [InlineData("14|123", DatabaseNotificationKind.Document, 0, 0, 123)]
    [InlineData("12|7", DatabaseNotificationKind.Fax, 0, 7, 0)]
    public void AuditedWireFormatsHaveTransportNeutralMeaning(string text, DatabaseNotificationKind kind, int employee, int folder, int doc)
    {
        Assert.True(LegacyNotificationParser.TryParse(Encoding.ASCII.GetBytes(text), out var notification));
        Assert.Equal(kind, notification!.Kind); Assert.Equal(employee, notification.EmployeeId);
        Assert.Equal(folder, notification.FolderId); Assert.Equal(doc, notification.DocumentId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("11")]
    [InlineData("11|1")]
    [InlineData("11|1|0")]
    [InlineData("11|1|0|2|r")]
    [InlineData("11|1|0|2|r|2")]
    [InlineData("11|1|0|2|+d|r")]
    [InlineData("11|1|0|2|+d|x|0")]
    [InlineData("11|1|0|-2147483648|-d")]
    [InlineData("11|1|0|-2|+d")]
    [InlineData("11|1|0|2|unknown")]
    [InlineData("11|0|0|2")]
    [InlineData("14|2147483648D")]
    [InlineData("14|0D")]
    [InlineData("14|1unknown")]
    [InlineData("14|1DDDDDDD")]
    [InlineData("12|-1")]
    [InlineData("15|1")]
    [InlineData("11|0\0")]
    [InlineData("11|0\n")]
    public void MalformedOrOtherProtocolNeverProducesAHint(string text)
    {
        Assert.False(LegacyNotificationParser.TryParse(Encoding.UTF8.GetBytes(text), out var notification));
        Assert.Null(notification);
    }

    [Fact]
    public void ParserBoundsBytesAndPreservesReadAndDocumentMarkers()
    {
        Assert.False(LegacyNotificationParser.TryParse(new byte[257], out _));
        Assert.False(LegacyNotificationParser.TryParse([255, 124, 48], out _));
        Assert.True(LegacyNotificationParser.TryParse("14|123De"u8, out var document));
        Assert.Equal("de", document!.Action);
        Assert.True(LegacyNotificationParser.TryParse("11|2|4|123|d|r|0"u8, out var work));
        Assert.False(work!.Read);
    }

    [Fact]
    public async Task BurstDuplicatesCoalesceBehindSingleOwnedRefresh()
    {
        var entered = Signal(); var release = Signal(); var delivered = Signal();
        int calls = 0; NotificationBatch? second = null;
        await using var queue = new NotificationQueue(async (batch, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1) { entered.SetResult(); await release.Task.WaitAsync(ct); }
            else { second = batch; delivered.TrySetResult(); }
        }, NullLogger<NotificationQueue>.Instance);
        Assert.True(queue.Publish(new(DatabaseNotificationKind.WorkRefresh)));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var hint = new DatabaseNotification(DatabaseNotificationKind.ReadState, 1, -1, 42, "r", false);
        for (int i = 0; i < 10_000; i++) Assert.True(queue.Publish(hint));
        release.SetResult(); await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(second!.Notifications); Assert.False(second.RequiresReconciliation); Assert.Equal(2, calls);
    }

    [Fact]
    public async Task OverflowRetainsFullRefreshInsteadOfUnboundedPackets()
    {
        var entered = Signal(); var release = Signal(); var delivered = Signal(); NotificationBatch? second = null;
        int calls = 0;
        await using var queue = new NotificationQueue(async (batch, ct) =>
        {
            if (Interlocked.Increment(ref calls) == 1) { entered.SetResult(); await release.Task.WaitAsync(ct); }
            else { second = batch; delivered.TrySetResult(); }
        }, NullLogger<NotificationQueue>.Instance);
        queue.RequestReconciliation(); await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        for (int i = 1; i <= 10_000; i++) queue.Publish(new(DatabaseNotificationKind.Document, DocumentId: i));
        release.SetResult(); await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(second!.RequiresReconciliation); Assert.Empty(second.Notifications); Assert.Equal(2, calls);
    }

    [Fact]
    public async Task HandlerFailureIsObservedAndNextEventReconcilesWithoutRetryLoop()
    {
        var logger = new FailureLogger(); var delivered = Signal(); int calls = 0; NotificationBatch? recovery = null;
        await using var queue = new NotificationQueue((batch, _) =>
        {
            if (Interlocked.Increment(ref calls) == 1) throw new InvalidOperationException("private details must not be logged");
            recovery = batch; delivered.TrySetResult(); return Task.CompletedTask;
        }, logger);
        queue.Publish(new(DatabaseNotificationKind.WorkRefresh));
        await logger.Failed.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, calls); Assert.DoesNotContain("private details", logger.Message);
        queue.Publish(new(DatabaseNotificationKind.WorkRefresh));
        await delivered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(recovery!.RequiresReconciliation); Assert.Equal(2, calls);
    }

    [Fact]
    public async Task ShutdownCancelsHandlerAndRejectsLatePackets()
    {
        var entered = Signal(); var finished = Signal();
        var queue = new NotificationQueue(async (_, ct) =>
        {
            entered.SetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            finally { finished.SetResult(); }
        }, NullLogger<NotificationQueue>.Instance);
        queue.Publish(new(DatabaseNotificationKind.WorkRefresh));
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await queue.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(finished.Task.IsCompleted); Assert.False(queue.RequestReconciliation());
        Assert.False(queue.Publish(new(DatabaseNotificationKind.WorkRefresh))); await queue.DisposeAsync();
    }

    [Fact]
    public async Task RealLoopbackPreservesExplicitReorderDuplicateDropDelayAndMalformedScenario()
    {
        await using var source = new UdpNotificationSource(new(IPAddress.Loopback, 0), IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var received = new ConcurrentQueue<int>(); var delivered = Signal();
        var running = source.RunAsync(hint => { received.Enqueue(hint.DocumentId); if (received.Count == 4) delivered.TrySetResult(); }, lifetime.Token);
        SimulatedDatagram Packet(string text, bool drop = false, int delay = 0) => new(Encoding.ASCII.GetBytes(text), TimeSpan.FromMilliseconds(delay), drop);
        await UdpNotificationSimulator.ReplayAsync(source.LocalEndpoint,
            [Packet("14|2D"), Packet("14|1D"), Packet("14|1D"), Packet("14|3D", drop: true), Packet("malformed"), Packet("14|4D", delay: 10)], lifetime.Token);
        await delivered.Task.WaitAsync(lifetime.Token); await lifetime.CancelAsync(); await running;
        Assert.Equal([2, 1, 1, 4], received.ToArray()); Assert.Equal(4, source.Accepted); Assert.Equal(1, source.Rejected);
    }

    [Fact]
    public async Task SocketDisposalCancelsIdleReceiveAndReleasesEndpoint()
    {
        var source = new UdpNotificationSource(new(IPAddress.Loopback, 0), IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
        var endpoint = source.LocalEndpoint; var running = source.RunAsync(_ => { }, default);
        Assert.Throws<InvalidOperationException>(() => { _ = source.RunAsync(_ => { }, default); });
        await source.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)); await running;
        await using var replacement = new UdpNotificationSource(endpoint, IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
        await source.DisposeAsync();
    }

    [Fact]
    public async Task SimulatorRejectsNonLoopbackAndOversizedScriptsBeforeAnyDelivery()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => UdpNotificationSimulator.ReplayAsync(new(IPAddress.Parse("192.0.2.1"), 10300), [], default));
        await Assert.ThrowsAsync<ArgumentException>(() => UdpNotificationSimulator.ReplayAsync(new(IPAddress.Loopback, 10300), [new(new byte[65_508])], default));
    }

    private static TaskCompletionSource Signal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
    private sealed class FailureLogger : Microsoft.Extensions.Logging.ILogger<NotificationQueue>
    {
        public TaskCompletionSource Failed { get; } = Signal();
        public string Message { get; private set; } = "";
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel level) => true;
        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel level, Microsoft.Extensions.Logging.EventId id,
            TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        { if (level == Microsoft.Extensions.Logging.LogLevel.Warning) { Message = formatter(state, exception); Failed.TrySetResult(); } }
    }
}
