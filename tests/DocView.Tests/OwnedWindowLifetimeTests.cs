using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class OwnedWindowLifetimeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FaultedMemberCloseReleasesCapturedOwnerAndPreservesRefresh(bool asynchronous)
    {
        var failure = new IOException("synthetic cleanup failure");
        var window = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        object captured = new(), replacement = new(); object? owner = captured;
        int closeCalls = 0, refreshCalls = 0, updates = 0; bool refreshRetained = false;
        var lifetime = new OwnedWindowLifetime(() => window.Task, () => { closeCalls++; return window.Task; },
            () => true, refresh => { refreshRetained |= refresh; if (ReferenceEquals(owner, captured)) owner = null; },
            () => { refreshCalls++; return Task.CompletedTask; }, () => updates++);
        if (!asynchronous) window.SetException(failure);
        var outcome = lifetime.Completion;
        if (asynchronous)
        {
            Assert.Same(captured, owner); Assert.False(outcome.IsCompleted);
            // A later owned window must never be cleared by this captured completion.
            owner = replacement; window.SetException(failure);
        }
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => outcome));
        Assert.Same(outcome, lifetime.CloseAsync());
        Assert.Equal(1, closeCalls); Assert.Equal(1, refreshCalls); Assert.Equal(1, updates);
        Assert.True(refreshRetained); Assert.True(lifetime.RequiresRefresh);
        if (asynchronous) Assert.Same(replacement, owner); else Assert.Null(owner);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UserAndOwnerCloseJoinOneObservedActualCloseAndDrain(bool failure)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var drained = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int waits = 0, closeRequests = 0, releases = 0, observations = 0;
        async Task WindowOutcome() { waits++; await closed.Task; await drained.Task; }
        var lifetime = new OwnedWindowLifetime(WindowOutcome,
            () => { closeRequests++; closed.TrySetResult(); return WindowOutcomeWithoutRestart(); },
            () => false, _ => releases++, () => Task.CompletedTask, () => { });
        async Task WindowOutcomeWithoutRestart() { await closed.Task; await drained.Task; }
        async Task Observe() { try { await lifetime.Completion; } catch (IOException) { observations++; } }
        var observer = Observe(); var normalOutcome = lifetime.Completion;
        Assert.Same(normalOutcome, lifetime.CloseAsync());
        Assert.Same(normalOutcome, lifetime.CloseAsync());
        await closed.Task;
        Assert.Equal(0, releases); Assert.False(observer.IsCompleted);
        if (failure) drained.SetException(new IOException("synthetic drain failure")); else drained.SetResult();
        await observer;
        Assert.Equal(1, waits); Assert.Equal(1, closeRequests); Assert.Equal(1, releases);
        Assert.Equal(failure ? 1 : 0, observations);
    }

    [Fact]
    public async Task RefreshFailureDoesNotLoseReleaseOrStickyUncertainOutcome()
    {
        var cleanupFailure = new IOException("synthetic cleanup failure");
        var readFailure = new TimeoutException("synthetic reconciliation read failure");
        var window = Task.FromException(cleanupFailure); bool released = false; int updates = 0, reads = 0;
        var lifetime = new OwnedWindowLifetime(() => window, () => window, () => true,
            _ => released = true, () => { Assert.True(released); reads++; return Task.FromException(readFailure); },
            () => updates++);
        var errors = await Assert.ThrowsAsync<AggregateException>(() => lifetime.Completion);
        Assert.Equal(new Exception[] { cleanupFailure, readFailure }, errors.InnerExceptions);
        Assert.True(released); Assert.True(lifetime.RequiresRefresh); Assert.Equal(1, reads); Assert.Equal(1, updates);
    }

    [Fact]
    public async Task SynchronousShowFailureStillClosesReleasesAndUpdatesCaller()
    {
        int closes = 0, releases = 0, updates = 0;
        var failure = new InvalidOperationException("synthetic show failure");
        var lifetime = new OwnedWindowLifetime(() => throw failure,
            () => { closes++; return Task.CompletedTask; }, () => false, _ => releases++,
            () => Task.CompletedTask, () => updates++);
        Assert.Same(failure, await Assert.ThrowsAsync<InvalidOperationException>(() => lifetime.Completion));
        Assert.Equal(1, closes); Assert.Equal(1, releases); Assert.Equal(1, updates);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChildClosedBeforeOrDuringFinishIsNotClosedAgain(bool duringFinish)
    {
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int finishes = 0, closeCalls = 0;
        var child = new OwnedChildWindowClosure(() => { finishes++; return finish.Task; }, () => closeCalls++);
        if (!duringFinish) child.NotifyClosed();
        var outcome = child.FinishAndCloseAsync();
        Assert.Same(outcome, child.FinishAndCloseAsync());
        if (duringFinish) child.NotifyClosed();
        Assert.False(outcome.IsCompleted); finish.SetResult();
        await outcome;
        Assert.Equal(1, finishes); Assert.Equal(0, closeCalls);
    }

    [Fact]
    public async Task ChildFinishClosesExactlyOnceAndStillWaitsActualClosed()
    {
        int finishes = 0, closeCalls = 0;
        var child = new OwnedChildWindowClosure(() => { finishes++; return Task.CompletedTask; }, () => closeCalls++);
        var outcome = child.FinishAndCloseAsync();
        Assert.Same(outcome, child.FinishAndCloseAsync()); Assert.False(outcome.IsCompleted);
        Assert.Equal(1, closeCalls); child.NotifyClosed(); await outcome;
        Assert.Equal(1, finishes); Assert.Equal(1, closeCalls);
    }

    [Fact]
    public async Task ChildFinishFailureIsReportedAfterActualClosure()
    {
        var failure = new IOException("synthetic finish failure"); int closes = 0;
        var child = new OwnedChildWindowClosure(() => Task.FromException(failure), () => closes++);
        var outcome = child.FinishAndCloseAsync();
        Assert.False(outcome.IsCompleted); Assert.Equal(1, closes);
        child.NotifyClosed(); Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => outcome));
    }

    [Fact]
    public async Task FailedChildFinishStillReconcilesCapturedEditorOnceAfterClosed()
    {
        var failure = new IOException("synthetic child finish failure");
        int reconciliations = 0; bool refreshRequired = false;
        OwnedChildWindowClosure? child = null;
        child = new(() => Task.FromException(failure), () => { }, () =>
        {
            Assert.True(child!.Closed.IsCompletedSuccessfully);
            reconciliations++; refreshRequired = true; return Task.CompletedTask;
        });
        var outcome = child.FinishAndCloseAsync();
        Assert.Equal(0, reconciliations); child.NotifyClosed();
        Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => outcome));
        Assert.Same(outcome, child.FinishAndCloseAsync());
        Assert.True(refreshRequired); Assert.Equal(1, reconciliations);
    }
}
