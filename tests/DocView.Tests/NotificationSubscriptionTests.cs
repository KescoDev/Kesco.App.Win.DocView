using System.Collections.Concurrent;
using System.Threading.Channels;
using DocView.Application;
using DocView.Simulation;
using DocView.Infrastructure;
using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

public sealed class NotificationSubscriptionTests
{
    [Fact]
    public async Task FullSessionUsesRealLoopbackReceiversAndKeepsRenewalOffTheReceiveCallback()
    {
        var store = new ObservedStore(); var received = Channel.CreateUnbounded<DatabaseNotification>();
        var factory = new UdpNotificationReceiverFactory(IPAddress.Loopback, IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
        await using var session = new NotificationSubscriptionSession(store, factory, hint => received.Writer.TryWrite(hint),
            NullLogger<NotificationSubscriptionSession>.Instance, NullLogger<NotificationQueue>.Instance);
        session.SelectDocument(125); await store.Next("ensure:14:125");
        var endpoint = store.Inner.Registrations.Single(s => s.Condition == 14).Endpoint;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await UdpNotificationSimulator.ReplayAsync(new(IPAddress.Parse(endpoint.Address), endpoint.Port),
            [new(Encoding.ASCII.GetBytes("14|125D"))], timeout.Token);
        Assert.Equal(125, (await received.Reader.ReadAsync(timeout.Token)).DocumentId);
        await store.Next("ensure:14:125"); Assert.Equal(1, store.Inner.UsageCount(125));
        await session.DisposeAsync(); Assert.Empty(store.Inner.Registrations);
        await using var rebound = new UdpNotificationSource(new(IPAddress.Loopback, endpoint.Port), IPAddress.Loopback, NullLogger<UdpNotificationSource>.Instance);
    }
    [Theory]
    [InlineData("0.0.0.0", 10300)] [InlineData("localhost", 10300)] [InlineData("::1", 10300)]
    [InlineData("127.1", 10300)] [InlineData("127.0.0.1", 0)] [InlineData("127.0.0.1", 65536)]
    public void InvalidEndpointCannotReachPersistence(string address, int port) => Assert.ThrowsAny<ArgumentException>(() => new NotificationEndpoint(address, port));

    [Fact]
    public async Task UnavailableNativeSenderCreatesNoSocketAndNoRegistration()
    {
        var store = new ObservedStore { Context = new(1, false) }; var factory = new Receivers();
        await using var session = Session(store, factory);
        session.RequestReconciliation(); await store.Next("context"); await session.DisposeAsync();
        Assert.Empty(factory.Created); Assert.Empty(store.Inner.Registrations); Assert.Contains("unavailable", session.Status);
    }

    [Fact]
    public async Task OpeningRenewingSwitchingAndClosingPreserveUsageAndEndpointOwnership()
    {
        var store = new ObservedStore(); var factory = new Receivers(); var published = new ConcurrentQueue<DatabaseNotification>();
        await using var session = Session(store, factory, published.Enqueue);
        session.SelectDocument(125); await store.Next("ensure:14:125");
        Assert.Equal(2, factory.Created.Count); Assert.Equal(1, store.Inner.UsageCount(125));
        session.RequestReconciliation(); await store.Next("ensure:14:125"); Assert.Equal(1, store.Inner.UsageCount(125));
        var docReceiver = factory.Created[1];
        docReceiver.Emit(new(DatabaseNotificationKind.Document, DocumentId: 999)); Assert.Empty(published);
        docReceiver.Emit(new(DatabaseNotificationKind.Document, DocumentId: 125)); await store.Next("ensure:14:125"); Assert.Single(published);
        session.SelectDocument(126); await store.Next("ensure:14:126");
        Assert.True(docReceiver.Disposed); Assert.Equal(1, store.Inner.UsageCount(126));
        Assert.DoesNotContain(store.Inner.Registrations, s => s.Condition == 14 && s.Parameter == 125);
        await session.DisposeAsync(); Assert.Empty(store.Inner.Registrations); Assert.All(factory.Created, r => Assert.True(r.Disposed));
        Assert.False(session.RequestReconciliation()); Assert.True(store.RemovalObservedBoundReceiver);
    }

    [Fact]
    public async Task LostPacketsExpireTrustAndExplicitRecoveryRecreatesWithOriginalInsertEffect()
    {
        var store = new ObservedStore(); var factory = new Receivers(); await using var session = Session(store, factory);
        session.SelectDocument(125); await store.Next("ensure:14:125");
        var subscription = store.Inner.Registrations.Single(s => s.Condition == 14);
        for (int i = 0; i < 3; i++) store.Inner.Sent(subscription.Endpoint);
        Assert.DoesNotContain(subscription, store.Inner.Registrations);
        session.RequestReconciliation(); await store.Next("ensure:14:125");
        Assert.Equal(2, store.Inner.UsageCount(125)); Assert.Contains(subscription, store.Inner.Registrations);
    }

    [Fact]
    public async Task UncertainOpeningIsNotRepeatedAsANewSessionAndCleanupStillRuns()
    {
        var store = new ObservedStore { FailFirstDocumentAfterWrite = true }; var factory = new Receivers();
        await using var session = Session(store, factory);
        session.SelectDocument(125); await store.Next("uncertain");
        session.RequestReconciliation(); await store.Next("ensure:14:125");
        Assert.Equal(1, store.Inner.UsageCount(125));
        Assert.Equal(new[] { true, false }, store.DocumentAttempts.ToArray());
        await session.DisposeAsync(); Assert.Empty(store.Inner.Registrations);
    }

    [Fact]
    public async Task BurstSelectionKeepsOneLifecycleWriterAndClosesOldDocumentBeforeReplacement()
    {
        var store = new ObservedStore { Block = true }; var factory = new Receivers(); await using var session = Session(store, factory);
        session.SelectDocument(125); await store.Next("blocked");
        for (int i = 0; i < 1000; i++) session.SelectDocument(i % 2 == 0 ? 125 : 126);
        store.Release.TrySetResult(); await store.Next("ensure:14:126");
        Assert.Equal(1, store.Maximum); Assert.InRange(store.Inner.Registrations.Count, 1, 2);
        await session.DisposeAsync(); Assert.Empty(store.Inner.Registrations);
    }

    [Fact]
    public async Task CancellationDuringUncertainOpenCleansUpBeforeReleasingSocket()
    {
        var store = new ObservedStore { Block = true }; var factory = new Receivers(); var session = Session(store, factory);
        session.RequestReconciliation(); await store.Next("blocked");
        await session.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Empty(store.Inner.Registrations); Assert.All(factory.Created, r => Assert.True(r.Disposed));
    }

    [Fact]
    public async Task NumericFaxFolderRegistrationRoutesOnlyItsOwnHintsAndCleansUpBoundSockets()
    {
        var store = new ObservedStore(); var factory = new Receivers(); var published = new List<DatabaseNotification>();
        await using var session = Session(store, factory, hint => published.Add(hint));
        session.SelectFaxFolders([9]); await store.Next("ensure:12:9");
        var subscription = Assert.Single(store.Inner.Registrations, item => item.Condition == 12);
        var receiver = factory.Created.Single(item => item.Endpoint == subscription.Endpoint);
        receiver.Emit(new(DatabaseNotificationKind.Fax, FolderId: 10));
        receiver.Emit(new(DatabaseNotificationKind.Document, DocumentId: 9)); Assert.Empty(published);
        receiver.Emit(new(DatabaseNotificationKind.Fax, FolderId: 9)); await store.Next("ensure:12:9");
        Assert.Equal(9, Assert.Single(published).FolderId); Assert.Equal(0, store.Inner.UsageCount(9));
        session.SelectFaxFolders([]); await store.Next("remove");
        Assert.DoesNotContain(store.Inner.Registrations, item => item.Condition == 12); Assert.True(receiver.Disposed);
        receiver.Emit(new(DatabaseNotificationKind.Fax, FolderId: 9));
        Assert.Single(published);
        await session.DisposeAsync(); Assert.Empty(store.Inner.Registrations); Assert.True(store.RemovalObservedBoundReceiver);
        Assert.All(factory.Created, item => Assert.True(item.Disposed));
    }

    private static NotificationSubscriptionSession Session(ObservedStore store, Receivers factory, Action<DatabaseNotification>? publish = null)
    {
        store.Factory = factory;
        return new(store, factory, publish ?? (_ => { }), NullLogger<NotificationSubscriptionSession>.Instance, NullLogger<NotificationQueue>.Instance);
    }
    private sealed class ObservedStore : INotificationSubscriptionStore
    {
        internal readonly SimulatedNotificationSubscriptionStore Inner = new();
        internal NotificationSubscriptionContext? Context { set => Inner.Context = value; }
        internal Receivers? Factory; internal bool RemovalObservedBoundReceiver = true, FailFirstDocumentAfterWrite, Block;
        internal int Maximum; private int active;
        internal readonly List<bool> DocumentAttempts = [];
        private readonly Channel<string> events = Channel.CreateUnbounded<string>();
        internal readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal async Task Next(string expected)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            while (await events.Reader.ReadAsync(timeout.Token) != expected) { }
        }
        public async Task<NotificationSubscriptionContext?> GetContextAsync(CancellationToken token)
        { var result = await Inner.GetContextAsync(token); events.Writer.TryWrite("context"); return result; }
        public async Task<bool> EnsureAsync(NotificationSubscription request, bool opening, CancellationToken token)
        {
            Maximum = Math.Max(Maximum, Interlocked.Increment(ref active));
            try
            {
                if (request.Condition == 14) DocumentAttempts.Add(opening);
                bool result = await Inner.EnsureAsync(request, opening, token);
                if (Block) { events.Writer.TryWrite("blocked"); await Release.Task.WaitAsync(token); }
                if (request.Condition == 14 && FailFirstDocumentAfterWrite)
                { FailFirstDocumentAfterWrite = false; events.Writer.TryWrite("uncertain"); throw new NotificationSubscriptionException("synthetic"); }
                events.Writer.TryWrite($"ensure:{request.Condition}:{request.Parameter}"); return result;
            }
            finally { Interlocked.Decrement(ref active); }
        }
        public async Task RemoveAsync(NotificationSubscription request, CancellationToken token)
        {
            if (Factory is not null) RemovalObservedBoundReceiver &= Factory.Created.Single(r => r.Endpoint == request.Endpoint).Disposed == false;
            await Inner.RemoveAsync(request, token); events.Writer.TryWrite("remove");
        }
    }
    private sealed class Receivers : INotificationReceiverFactory
    {
        internal readonly List<Receiver> Created = [];
        public INotificationReceiver Create() { var result = new Receiver(10300 + Created.Count); Created.Add(result); return result; }
    }
    private sealed class Receiver(int port) : INotificationReceiver
    {
        public NotificationEndpoint Endpoint { get; } = new("127.0.0.1", port);
        private Action<DatabaseNotification>? publish; internal bool Disposed;
        public async Task RunAsync(Action<DatabaseNotification> callback, CancellationToken token)
        { publish = callback; try { await Task.Delay(Timeout.InfiniteTimeSpan, token); } catch (OperationCanceledException) when (token.IsCancellationRequested) { } }
        internal void Emit(DatabaseNotification hint) => publish!(hint);
        public ValueTask DisposeAsync() { Disposed = true; return ValueTask.CompletedTask; }
    }
}
