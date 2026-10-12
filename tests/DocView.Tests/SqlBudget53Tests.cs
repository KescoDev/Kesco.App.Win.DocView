using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>Actual A callers with executor-shaped controlled SQL phases; no database or browser is started.</summary>
public sealed class SqlBudget53Tests
{
    [Fact]
    public async Task FormMetadataAndFallbackExceedOldTenSecondsAndRetainExactCallerToken()
    {
        var clock = new ManualClock();
        using var owner = new DatabaseAwareDeadline(TimeSpan.FromSeconds(10), clock);
        var reader = new FormReader(token => Sql(clock, token, owner.Token));
        var addresses = new Addresses(token => Sql(clock, token, owner.Token));
        var service = new ElectronicFormNavigationService(reader, new ElectronicFormNavigationPolicy(), NullLogger.Instance, addresses);
        var result = await service.ResolveAsync(new DocumentNodeContext(42), 42, Guid.Empty, true, true, null,
            new HashSet<string> { "https://fixture.invalid" }, owner.Token);
        Assert.Equal("fixture.invalid", result.Host);
        Assert.Equal(owner.Token, reader.Seen);
        Assert.Equal(owner.Token, addresses.Seen);
        Assert.Equal(TimeSpan.FromSeconds(70), clock.Elapsed);
        Assert.False(owner.IsCancellationRequested);
        clock.Advance(TimeSpan.FromSeconds(11));
        Assert.True(owner.IsCancellationRequested);
    }

    [Fact]
    public async Task EmployeeAddressExceedsOldThirtySecondsWithoutReplacingCallerToken()
    {
        var clock = new ManualClock();
        using var owner = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30), clock);
        var addresses = new Addresses(token => Sql(clock, token, owner.Token));
        Assert.EndsWith("42", (await new EmployeeProfileNavigation(addresses).ResolveAsync(42, owner.Token)).AbsoluteUri);
        Assert.Equal(owner.Token, addresses.Seen);
        Assert.False(owner.IsCancellationRequested);
    }

    [Fact]
    public async Task NestedPropertyReadAndRecheckExcludeSequentialSqlButResumeNonSqlBudget()
    {
        var clock = new ManualClock();
        using var owner = new DatabaseAwareDeadline(TimeSpan.FromSeconds(10), clock);
        var store = new DocumentPropertyServiceTests.Store { BeforeRead = token => Sql(clock, token, owner.Token) };
        var service = new DocumentPropertyService(store, NullLogger<DocumentPropertyService>.Instance, clock);
        Assert.NotNull(await service.ReadAsync(DocumentPropertyServiceTests.Scope, 1, owner.Token));
        Assert.NotNull(await service.ReadAsync(DocumentPropertyServiceTests.Scope, 1, owner.Token));
        Assert.Equal(TimeSpan.FromSeconds(70), clock.Elapsed);
        Assert.False(owner.IsCancellationRequested);
        clock.Advance(TimeSpan.FromSeconds(11));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ReadAsync(DocumentPropertyServiceTests.Scope, 1, owner.Token));
        Assert.Equal(0, store.Saves);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CallerOrOwnerCloseCancelsFormReadInsideSuspendedSql(bool employee)
    {
        using var caller = new CancellationTokenSource();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        async Task Wait(CancellationToken token)
        {
            Assert.Equal(caller.Token, token);
            using var sql = DatabaseAwareDeadline.SuspendForDatabase();
            entered.TrySetResult();
            await Task.Delay(Timeout.Infinite, token);
        }
        Task work = employee ? new EmployeeProfileNavigation(new Addresses(Wait)).ResolveAsync(42, caller.Token) :
            new ElectronicFormNavigationService(new FormReader(Wait), new ElectronicFormNavigationPolicy(), NullLogger.Instance)
                .ResolveAsync(new DocumentNodeContext(42), 42, Guid.Empty, true, true, null, new HashSet<string>(), caller.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(2));
        caller.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => work.WaitAsync(TimeSpan.FromSeconds(2)));
    }

    [Fact]
    public async Task PropertyNonSqlAdapterStillHasFiniteBudget()
    {
        var clock = new ManualClock();
        var store = new DocumentPropertyServiceTests.Store { BeforeRead = token =>
        {
            clock.Advance(TimeSpan.FromSeconds(31));
            token.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        }};
        var service = new DocumentPropertyService(store, NullLogger<DocumentPropertyService>.Instance, clock);
        var failure = await Assert.ThrowsAsync<DocumentPropertyException>(() => service.ReadAsync(DocumentPropertyServiceTests.Scope, 1, default));
        Assert.False(failure.MayHaveCommitted);
    }

    internal static Task Sql(ManualClock clock, CancellationToken token, CancellationToken owner)
    {
        using var sql = DatabaseAwareDeadline.SuspendForDatabase();
        clock.Advance(TimeSpan.FromSeconds(35));
        token.ThrowIfCancellationRequested();
        owner.ThrowIfCancellationRequested();
        return Task.CompletedTask;
    }

    private sealed class FormReader(Func<CancellationToken, Task> read) : IElectronicFormReader
    {
        internal CancellationToken Seen;
        public async Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int documentId, CancellationToken token)
        { Seen = token; await read(token); return new(documentId, 1, true, true, ""); }
    }
    private sealed class Addresses(Func<CancellationToken, Task> read) : IWebFormAddressReader
    {
        internal CancellationToken Seen;
        public async Task<Uri?> ReadAsync(WebFormAddressKind kind, CancellationToken token)
        { Seen = token; await read(token); return new("https://fixture.invalid/form?id="); }
    }

    internal sealed class ManualClock : TimeProvider
    {
        private long ticks;
        private readonly List<ManualTimer> timers = [];
        public TimeSpan Elapsed => TimeSpan.FromTicks(ticks);
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch + Elapsed;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        { var timer = new ManualTimer(this, callback, state); timers.Add(timer); timer.Change(dueTime, period); return timer; }
        internal void Advance(TimeSpan duration)
        { ticks += duration.Ticks; foreach (var timer in timers.ToArray()) timer.Fire(); }
        private sealed class ManualTimer(ManualClock clock, TimerCallback callback, object? state) : ITimer
        {
            private long due = long.MaxValue;
            private bool disposed;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            { if (disposed) return false; due = dueTime == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.ticks + dueTime.Ticks; return true; }
            internal void Fire() { if (!disposed && clock.ticks >= due) { due = long.MaxValue; callback(state); } }
            public void Dispose() { disposed = true; due = long.MaxValue; }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
