using DocView.Application;

namespace DocView.Tests;

[CollectionDefinition("Database activity", DisableParallelization = true)]
public sealed class DatabaseActivityCollection { }

[Collection("Database activity")]
public sealed class DatabaseActivityTests
{
    [Fact]
    public async Task DetailedEventsJoinEachBeginToOneEndWithoutLosingParallelOwnership()
    {
        var changes = new System.Collections.Concurrent.ConcurrentQueue<DatabaseActivityChange>();
        using var observer = DatabaseActivity.ObserveChanges(change => { changes.Enqueue(change); return Task.CompletedTask; });
        var first = await DatabaseActivity.EnterAsync();
        var second = await DatabaseActivity.EnterAsync();
        second.Dispose(); second.Dispose(); first.Dispose();
        var events = changes.ToArray();
        Assert.Equal(4, events.Length);
        Assert.Equal(new[] { 1, 2, 1, 0 }, events.Select(change => change.ActiveCount));
        Assert.Equal(new[] { true, true, false, false }, events.Select(change => change.Entering));
        Assert.Equal(events[0].ScopeId, events[3].ScopeId);
        Assert.Equal(events[1].ScopeId, events[2].ScopeId);
        Assert.NotEqual(events[0].ScopeId, events[1].ScopeId);
        Assert.True(events.Zip(events.Skip(1)).All(pair => pair.First.Version < pair.Second.Version));
        Assert.Equal(0, DatabaseActivity.ActiveCount);
    }
    [Fact]
    public async Task NestedParallelOwnersAndDuplicateDisposeCannotReleaseOtherOperations()
    {
        Assert.Equal(0, DatabaseActivity.ActiveCount);
        var first = await DatabaseActivity.EnterAsync();
        var second = await Task.Run(DatabaseActivity.EnterAsync);
        Assert.Equal(2, DatabaseActivity.ActiveCount);
        first.Dispose(); first.Dispose();
        Assert.Equal(1, DatabaseActivity.ActiveCount);
        second.Dispose(); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }
    [Fact]
    public async Task ConnectionWorkWaitsForPresentationEntryAcknowledgement()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var acknowledge = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var observer = DatabaseActivity.Observe(async entering => { if (entering) { entered.SetResult(); await acknowledge.Task; } });
        var pending = DatabaseActivity.EnterAsync();
        await entered.Task; Assert.False(pending.IsCompleted); Assert.Equal(1, DatabaseActivity.ActiveCount);
        acknowledge.SetResult(); using var scope = await pending;
    }
    [Fact]
    public async Task ObservationFailureDoesNotChangeDatabaseDispatchAndCancelledWorkRemainsOwnedUntilDrain()
    {
        using var observer = DatabaseActivity.Observe(_ => throw new InvalidOperationException("UI observer unavailable"));
        using var cancellation = new CancellationTokenSource();
        var scope = await DatabaseActivity.EnterAsync(); cancellation.Cancel();
        Assert.Equal(1, DatabaseActivity.ActiveCount);
        scope.Dispose(); Assert.Equal(0, DatabaseActivity.ActiveCount);
    }
}
