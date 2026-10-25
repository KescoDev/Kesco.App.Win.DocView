namespace DocView.Application;

/// <summary>Owns one exact-image write exclusion and its queue fence until an observed provider disposition.</summary>
public sealed class DocumentEditingRemainderReservation : IAsyncDisposable
{
    private readonly Func<EditingRemainderReplacementOutcome, Task> finish;
    private readonly object sync = new();
    private Task? completion;
    internal DocumentEditingRemainderReservation(Func<EditingRemainderReplacementOutcome, Task> finish) => this.finish = finish;

    /// <summary>Publishes one owned finish operation; cancellation before acceptance leaves the default-unknown disposal available.</summary>
    public Task FinishAsync(EditingRemainderReplacementOutcome outcome, CancellationToken token = default)
    {
        if (!Enum.IsDefined(outcome)) throw new ArgumentOutOfRangeException(nameof(outcome));
        token.ThrowIfCancellationRequested();
        TaskCompletionSource observation;
        lock (sync)
        {
            if (completion is not null) return completion;
            observation = new(TaskCreationOptions.RunContinuationsAsynchronously); completion = observation.Task;
        }
        _ = ObserveAsync(outcome, observation); return completion;
    }
    /// <summary>An unobserved provider outcome freezes the retained draft conservatively; disposal never authorizes replay.</summary>
    public ValueTask DisposeAsync()
    {
        return new(FinishAsync(EditingRemainderReplacementOutcome.OutcomeUnknown));
    }
    private async Task ObserveAsync(EditingRemainderReplacementOutcome outcome, TaskCompletionSource observation)
    {
        try { await finish(outcome).ConfigureAwait(false); observation.TrySetResult(); }
        catch (Exception error) { observation.TrySetException(error); }
    }
}
