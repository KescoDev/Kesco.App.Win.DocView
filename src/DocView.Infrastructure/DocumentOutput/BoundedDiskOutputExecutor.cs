using System.Threading.Channels;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Owned off-context local I/O pumps; synchronous metadata calls never run on the submitting UI context.</summary>
/// <remarks>Two workers and eight admitted jobs bound work. Real copies use async streams inside jobs. Dispose
/// drains all admitted jobs; no Task.Run per operation, abandoned native call or unobserved exception. Cancellation
/// is cooperative: the local kernel call itself cannot be forcibly interrupted by this in-process executor.</remarks>
internal sealed class BoundedDiskOutputExecutor : IAsyncDisposable
{
    private readonly Channel<Func<ValueTask>> queue = Channel.CreateBounded<Func<ValueTask>>(8);
    private readonly Task[] workers;
    private int admitted;
    private int closing;

    internal BoundedDiskOutputExecutor() => workers = [Task.Run(PumpAsync), Task.Run(PumpAsync)];
    internal int Admitted => Volatile.Read(ref admitted);

    internal Task<T> RunAsync<T>(Func<CancellationToken, ValueTask<T>> action, CancellationToken token)
    {
        if (Volatile.Read(ref closing) != 0)
            return Task.FromException<T>(new DiskOutputFilesystemException(DiskOutputIssue.DestinationUnavailable));
        if (Interlocked.Increment(ref admitted) > 8)
        {
            Interlocked.Decrement(ref admitted);
            return Task.FromException<T>(new DiskOutputFilesystemException(DiskOutputIssue.CapacityExceeded));
        }
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        if (!queue.Writer.TryWrite(async () =>
        {
            T? result = default;
            Exception? failure = null;
            try { deadline.Token.ThrowIfCancellationRequested(); result = await action(deadline.Token).ConfigureAwait(false); }
            catch (Exception error) { failure = error; }
            finally { Interlocked.Decrement(ref admitted); deadline.Dispose(); }
            if (failure is OperationCanceledException && !token.IsCancellationRequested)
                completion.TrySetException(new DiskOutputFilesystemException(DiskOutputIssue.TimedOut));
            else if (failure is OperationCanceledException cancelled) completion.TrySetCanceled(cancelled.CancellationToken);
            else if (failure is not null) completion.TrySetException(failure);
            else completion.TrySetResult(result!);
        }))
        {
            Interlocked.Decrement(ref admitted);
            deadline.Dispose();
            completion.TrySetException(new DiskOutputFilesystemException(DiskOutputIssue.DestinationUnavailable));
        }
        return completion.Task;
    }

    private async Task PumpAsync()
    {
        await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
            await job().ConfigureAwait(false);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closing, 1) == 0) queue.Writer.TryComplete();
        await Task.WhenAll(workers).ConfigureAwait(false);
    }
}
