using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Объединяет уведомления БД для одного асинхронного обработчика обновления без периодического опроса.</summary>
/// <remarks>
/// UDP and explicit recovery events call Publish/RequestReconciliation from any thread.
/// At most 256 distinct pending hints and one wake-up are retained; overflow becomes a full-refresh
/// request. The consumer runs off the caller's synchronization context, awaits every handler task,
/// and never overlaps handlers. A UI adapter must asynchronously marshal application of results.
/// A failed batch remains a reconciliation requirement until the next event, not an automatic retry loop.
/// The owning window/session must await disposal before disposing handler dependencies.
/// </remarks>
public sealed class NotificationQueue : IAsyncDisposable
{
    /// <summary>Максимальное число различных уведомлений, ожидающих за активным обновлением.</summary>
    public const int Capacity = 256;
    // Protects the pending set, overflow flag and acceptance/shutdown boundary as one state.
    private readonly object gate = new();
    private readonly HashSet<DatabaseNotification> pending = [];
    private readonly Channel<bool> wake = Channel.CreateBounded<bool>(new BoundedChannelOptions(1)
    { SingleReader = true, FullMode = BoundedChannelFullMode.DropWrite });
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<NotificationBatch, CancellationToken, Task> handler;
    private readonly ILogger<NotificationQueue> logger;
    private readonly Task consumer;
    private bool reconcile, stopped;
    private Task? disposal;

    /// <summary>Запускает управляемый обработчик, бездействующий до сигнала; обработчик обязан соблюдать отмену и сроки.</summary>
    public NotificationQueue(Func<NotificationBatch, CancellationToken, Task> handler, ILogger<NotificationQueue> logger)
    {
        this.handler = handler ?? throw new ArgumentNullException(nameof(handler));
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
        consumer = Task.Run(ConsumeAsync);
    }

    /// <summary>Неблокирующая точка приёма уведомлений; дубликаты объединяются, переполнение запрашивает сверку.</summary>
    /// <returns>False after shutdown; true means accepted as a hint or full-refresh requirement.</returns>
    public bool Publish(DatabaseNotification notification)
    {
        ArgumentNullException.ThrowIfNull(notification);
        lock (gate)
        {
            if (stopped) return false;
            if (!reconcile && !pending.Contains(notification))
            {
                if (pending.Count < Capacity) pending.Add(notification);
                else { pending.Clear(); reconcile = true; }
            }
            wake.Writer.TryWrite(true);
            return true;
        }
    }

    /// <summary>Планирует обновление по достоверным данным после явного переподключения, возобновления или ручного восстановления.</summary>
    public bool RequestReconciliation()
    {
        lock (gate)
        {
            if (stopped) return false;
            pending.Clear(); reconcile = true; wake.Writer.TryWrite(true); return true;
        }
    }

    private async Task ConsumeAsync()
    {
        try
        {
            await foreach (var _ in wake.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                NotificationBatch batch;
                lock (gate)
                {
                    if (pending.Count == 0 && !reconcile) continue;
                    batch = new(Array.AsReadOnly(pending.ToArray()), reconcile);
                    pending.Clear(); reconcile = false;
                }
                var operation = Guid.NewGuid();
                var started = System.Diagnostics.Stopwatch.StartNew();
                logger.LogDebug("Notification refresh {OperationId} started: hints={Count}, reconcile={Reconcile}", operation, batch.Notifications.Count, batch.RequiresReconciliation);
                try
                {
                    await handler(batch, lifetime.Token).ConfigureAwait(false);
                    logger.LogInformation("Notification refresh {OperationId} completed in {ElapsedMs} ms", operation, started.ElapsedMilliseconds);
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { break; }
                catch (Exception error)
                {
                    // Оставляем только требование восстановления; повтор не создаётся до реального следующего события.
                    lock (gate) { pending.Clear(); reconcile = true; }
                    logger.LogWarning("Notification refresh {OperationId} failed after {ElapsedMs} ms ({ErrorType}); next event must reconcile",
                        operation, started.ElapsedMilliseconds, error.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }

    /// <summary>Прекращает приём уведомлений, отменяет активное чтение и ожидает его; ожидающие чтения отбрасываются.</summary>
    public ValueTask DisposeAsync()
    {
        lock (gate) return new(disposal ??= DisposeCoreAsync());
    }

    private async Task DisposeCoreAsync()
    {
        stopped = true; pending.Clear(); wake.Writer.TryComplete();
        await lifetime.CancelAsync().ConfigureAwait(false);
        await consumer.ConfigureAwait(false);
        lifetime.Dispose();
    }
}
