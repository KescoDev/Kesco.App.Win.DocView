using DocView.Application;
using DocView.DataAccess;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using System.Data;
using System.Reflection;

namespace DocView.Tests;

public sealed class DatabaseAwareDeadlineTests
{
    [Theory]
    [InlineData(CommandType.Text)]
    [InlineData(CommandType.StoredProcedure)]
    public void ActualCommandBoundaryUses120AndHonorsExplicitOverride(CommandType type)
    {
        foreach (int timeout in new[] { 120, 19 })
        {
            var executor = timeout == 120 ? new SqlDatabaseExecutor("Server=synthetic", NullLogger<SqlDatabaseExecutor>.Instance) : new SqlDatabaseExecutor("Server=synthetic", NullLogger<SqlDatabaseExecutor>.Instance, timeout);
            using var command = new SqlCommand { CommandType = type };
            typeof(SqlDatabaseExecutor).GetMethod("ApplyCommandBudget", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(executor, [command, "Controlled"]);
            Assert.Equal(timeout, command.CommandTimeout);
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => new SqlDatabaseExecutor("", NullLogger<SqlDatabaseExecutor>.Instance, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => new SqlDatabaseExecutor("", NullLogger<SqlDatabaseExecutor>.Instance, 121));
    }
    [Fact]
    public void NestedAndQueuedBudgetsExcludeSqlButRetainRemainingNonSqlTimeAndCallerCancel()
    {
        var clock = new Clock(); using var caller = new CancellationTokenSource();
        using var outer = new DatabaseAwareDeadline(TimeSpan.FromSeconds(30), clock);
        using var queued = new DatabaseAwareDeadline(TimeSpan.FromSeconds(20), clock, activate: false);
        clock.Advance(5); using var active = queued.Activate();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(caller.Token, queued.Token, outer.Token);
        using (DatabaseAwareDeadline.SuspendForDatabase())
        {
            clock.Advance(119); Assert.False(outer.IsCancellationRequested); Assert.False(queued.IsCancellationRequested);
            using (DatabaseAwareDeadline.SuspendForDatabase()) { clock.Advance(120); Assert.False(linked.IsCancellationRequested); }
            caller.Cancel(); Assert.True(linked.IsCancellationRequested); Assert.False(outer.IsCancellationRequested);
        }
        clock.Advance(14); Assert.False(queued.IsCancellationRequested);
        clock.Advance(1); Assert.True(queued.IsCancellationRequested); Assert.False(outer.IsCancellationRequested);
        clock.Advance(10); Assert.True(outer.IsCancellationRequested);
    }
    internal sealed class Clock : TimeProvider
    {
        private long now;
        private readonly List<Timer> timers = [];
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        { var timer = new Timer(this, callback, state); timers.Add(timer); timer.Change(dueTime, period); return timer; }
        internal void Advance(int seconds)
        { now += TimeSpan.FromSeconds(seconds).Ticks; foreach (var timer in timers.ToArray()) timer.Fire(); }
        private sealed class Timer(Clock clock, TimerCallback callback, object? state) : ITimer
        {
            private long due = long.MaxValue; private bool disposed;
            public bool Change(TimeSpan time, TimeSpan period) { if (disposed) return false; due = time == Timeout.InfiniteTimeSpan ? long.MaxValue : clock.now + time.Ticks; return true; }
            internal void Fire() { if (!disposed && due <= clock.now) { due = long.MaxValue; callback(state); } }
            public void Dispose() { disposed = true; due = long.MaxValue; }
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
