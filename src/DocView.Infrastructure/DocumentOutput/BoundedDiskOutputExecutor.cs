using System.Threading.Channels;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Собственные циклы локального ввода-вывода вне контекста; синхронные метаданные не читаются в контексте вызывающего интерфейса.</summary>
/// <remarks>Two workers and eight admitted jobs bound work. Real copies use async streams inside jobs. Dispose
/// drains all admitted jobs; no Task.Run per operation, abandoned native call or unobserved exception. Cancellation
/// is cooperative: the local kernel call itself cannot be forcibly interrupted by this in-process executor.</remarks>
internal sealed class BoundedDiskOutputExecutor : IAsyncDisposable
{
    private readonly Channel<Func<ValueTask>> queue = Channel.CreateBounded<Func<ValueTask>>(8);
    private readonly Task[] workers;
    private readonly TimeSpan jobTimeout;
    private readonly Action<LocalDiskOutputWorkerObservation>? workerObserver;
    private int admitted;
    private int closing;

    /// <summary>Создаёт циклы только после проверки публикатора; фактические задачи наблюдаемы и удерживаются до их завершения Dispose.</summary>
    internal BoundedDiskOutputExecutor(LocalDiskOutputTestOptions? testOptions)
    {
        jobTimeout = testOptions?.EffectiveJobTimeout ?? LocalDiskOutputTestOptions.DefaultJobTimeout;
        workerObserver = testOptions?.WorkerObserver;
        workers = [StartWorker(0), StartWorker(1)];
    }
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
        deadline.CancelAfter(jobTimeout);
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

    private Task StartWorker(int workerId)
    {
        var worker = Task.Run(() => PumpAsync(workerId));
        Observe(LocalDiskOutputWorkerState.Created, workerId);
        return worker;
    }

    private async Task PumpAsync(int workerId)
    {
        Observe(LocalDiskOutputWorkerState.Started, workerId);
        try
        {
            await foreach (var job in queue.Reader.ReadAllAsync().ConfigureAwait(false))
                await job().ConfigureAwait(false);
        }
        finally { Observe(LocalDiskOutputWorkerState.Drained, workerId); }
    }

    private void Observe(LocalDiskOutputWorkerState state, int workerId)
    {
        try { workerObserver?.Invoke(new(state, workerId)); }
        catch (Exception) { /* Диагностический наблюдатель не может нарушить работу принадлежащего ему обработчика или оставить его без владельца. */ }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closing, 1) == 0) queue.Writer.TryComplete();
        await Task.WhenAll(workers).ConfigureAwait(false);
    }
}
