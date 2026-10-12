using DocView.Presentation.Core;

namespace DocView.Tests;

public sealed class Incident48MergeTests
{
    [Theory]
    [InlineData(true, false, 0)]
    [InlineData(true, true, 1)]
    [InlineData(false, false, 13)]
    [InlineData(false, true, 13)]
    public void LocalFileAndDirectoryNodesUseExistingPackagedArtwork(bool directory, bool expanded, int expected) =>
        Assert.Equal(expected, LocalFileTreeIcon.Index(directory, expanded));

    [Fact]
    public async Task PreviouslyFailedOpenDoesNotPermanentlyVetoLaterClose()
    {
        var open = Task.FromException(new IOException("Already reported opening failure"));
        await ExternalFileOpenDrain.WaitAsync(open, default);
        Assert.True(open.IsFaulted);
    }
    [Fact]
    public async Task CancelledOpenIsObservedWithoutReplayingOrReplacingThePreviousEditor()
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await ExternalFileOpenDrain.WaitAsync(Task.FromCanceled(cancellation.Token), default);
    }
    [Fact]
    public async Task ClosingDeadlineDoesNotPretendThatUnfinishedOpeningCleanupHasDrained()
    {
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => ExternalFileOpenDrain.WaitAsync(open.Task, cancellation.Token));
        Assert.False(open.Task.IsCompleted);
        open.SetException(new IOException("Cleanup ended later"));
        await ExternalFileOpenDrain.WaitAsync(open.Task, default);
    }
}
