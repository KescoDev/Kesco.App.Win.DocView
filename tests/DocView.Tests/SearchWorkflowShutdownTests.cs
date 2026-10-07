using DocView.Presentation.Core;

namespace DocView.Tests;

/// <summary>Protects the BUI04-A-CLOSE-01 close protocol without relying on timing or a Windows message loop.</summary>
public sealed class SearchWorkflowShutdownTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SyncAndAsyncCleanupQueueFinalCloseAndCompleteOnlyOnActualClosed(bool asynchronous)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new Queue<Action>(); int drains = 0, closes = 0;
        var model = new SearchWindowShutdown(() => { drains++; return asynchronous ? release.Task : Task.CompletedTask; }, queue.Enqueue, () => closes++);
        Assert.False(model.RequestClose()); Assert.True(model.IsClosing);
        Assert.False(model.RequestClose()); Assert.Equal(1, drains); Assert.Equal(0, closes);
        Assert.False(model.Completion.IsCompleted);
        if (asynchronous) { Assert.Empty(queue); release.SetResult(); }
        await model.Drain.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(model.Completion.IsCompleted); Assert.Equal(0, closes);
        Assert.Single(queue); queue.Dequeue()(); Assert.Equal(1, closes);
        Assert.True(model.RequestClose()); Assert.False(model.Completion.IsCompleted);
        model.NotifyClosed(); await model.Completion; Assert.Equal(1, drains);
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CleanupFailureIsObservedAfterActualClosedAndDoesNotSkipQueuedClose(bool asynchronous)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new Queue<Action>(); int closes = 0;
        var failure = new IOException("Synthetic cleanup failure");
        var model = new SearchWindowShutdown(async () => { if (asynchronous) await release.Task; throw failure; }, queue.Enqueue, () => closes++);
        Assert.False(model.RequestClose()); Assert.False(model.Completion.IsCompleted);
        release.SetResult(); await model.Drain.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.False(model.Completion.IsCompleted); queue.Dequeue()(); Assert.Equal(1, closes);
        model.NotifyClosed(); Assert.Same(failure, await Assert.ThrowsAsync<IOException>(() => model.Completion));
    }
    [Fact]
    public async Task IndependentResourcesDrainEvenWhenEarlierCleanupThrowsSynchronouslyOrAsynchronously()
    {
        var attempts = new List<int>();
        var failure = await Assert.ThrowsAsync<AggregateException>(() => SearchWindowShutdown.DrainAllAsync(
            () => { attempts.Add(1); throw new IOException(); },
            () => { attempts.Add(2); return Task.FromException(new InvalidOperationException()); },
            () => { attempts.Add(3); return Task.CompletedTask; }));
        Assert.Equal([1, 2, 3], attempts); Assert.Equal(2, failure.InnerExceptions.Count);
    }
    [Fact]
    public async Task OwnerCloseDuringDrainJoinsSameOutcomeAndQueuesOnlyOneClose()
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new Queue<Action>();
        var model = new SearchWindowShutdown(() => release.Task, queue.Enqueue, () => { });
        Assert.False(model.RequestClose()); Task owner = model.Completion;
        Assert.False(model.RequestClose()); Assert.Same(owner, model.Completion);
        release.SetResult(); await model.Drain.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(queue); queue.Dequeue()(); Assert.True(model.RequestClose());
        model.NotifyClosed(); await owner;
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FrameworkOwnerClosureWithoutClosingCallbackStillDrainsBeforeCompletion(bool requestFirst)
    {
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var queue = new Queue<Action>(); int drains = 0, closes = 0;
        var model = new SearchWindowShutdown(() => { drains++; return release.Task; }, queue.Enqueue, () => closes++);
        if (requestFirst) Assert.False(model.RequestClose());
        model.NotifyClosed(); Assert.True(model.IsClosing); Assert.False(model.Completion.IsCompleted);
        release.SetResult(); await model.Completion.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(1, drains); Assert.Empty(queue); Assert.Equal(0, closes);
    }
}
