using DocView.Presentation.Core;

namespace DocView.Tests.Mail;

public sealed class OwnedFeatureActionTests
{
    [Fact]
    public async Task ReentrantBusyObserverReceivesTheActualOwnedTask()
    {
        await using var model = new Model();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? observed = null;
        model.PropertyChanged += (_, _) => { if (model.IsBusy) observed = model.Run(_ => throw new InvalidOperationException()); };
        var action = model.Run(_ => release.Task);
        Assert.Same(action, observed); Assert.False(action.IsCompleted);
        var closing = model.DisposeAsync().AsTask(); Assert.False(closing.IsCompleted);
        release.SetResult(); await action; await closing;
    }

    [Fact]
    public async Task CompletionObserverStartingAnotherActionCannotReplaceFirstCallersTask()
    {
        await using var model = new Model();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? next = null; bool started = false;
        model.PropertyChanged += (_, _) =>
        {
            if (!model.IsBusy && !started) { started = true; next = model.Run(_ => release.Task); }
        };
        var first = model.Run(_ => Task.CompletedTask);
        Assert.True(first.IsCompletedSuccessfully); Assert.NotNull(next); Assert.False(next.IsCompleted);
        release.SetResult(); await next;
    }

    private sealed class Model : OwnedFeatureViewModel
    { public Task Run(Func<CancellationToken, Task> action) => RunAsync(action); }
}
