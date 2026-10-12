using DocView.Application;

namespace DocView.Tests;

[CollectionDefinition("Database activity", DisableParallelization = true)]
public sealed class DatabaseActivityCollection { }

[Collection("Database activity")]
public sealed class DatabaseActivityTests
{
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
