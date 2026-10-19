using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Logging;

namespace DocView.Application;

/// <summary>Ограниченная очередь однократного запуска с явной начальной готовностью и управляемым завершением.</summary>
/// <remarks>Only an injected consumer can perform UI/application work. Admission is not execution acceptance.
/// No automatic replay after failures, expiry, lost transport acknowledgment or partial command completion.</remarks>
public sealed class LegacyLaunchDispatcher : IAsyncDisposable
{
    private sealed record Entry(LegacyLaunchRequest Request, byte[] Fingerprint, TaskCompletionSource<LegacyLaunchReceipt> Completion);
    private readonly object gate = new();
    private readonly Dictionary<Guid, Entry> seen = [];
    private readonly Channel<Entry> queue;
    private readonly TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<LegacyLaunchCommand, CancellationToken, Task<LegacyLaunchReceipt>> execute;
    private readonly ILogger logger;
    private readonly TimeProvider clock;
    private readonly Task pump;
    private bool stopping;
    private int disposed;

    /// <summary>Запускает управляемое чтение, но команды не выполняются до явного MarkReady.</summary>
    public LegacyLaunchDispatcher(Func<LegacyLaunchCommand, CancellationToken, Task<LegacyLaunchReceipt>> execute,
        ILogger<LegacyLaunchDispatcher> logger, TimeProvider? clock = null, int capacity = 32)
    {
        ArgumentNullException.ThrowIfNull(execute); ArgumentNullException.ThrowIfNull(logger);
        if (capacity is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.execute = execute; this.logger = logger; this.clock = clock ?? TimeProvider.System;
        queue = Channel.CreateBounded<Entry>(new BoundedChannelOptions(capacity) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        pump = PumpAsync();
    }

    /// <summary>Проверяет и фиксирует запрос; повторный идентификатор не ставит ещё одно действие в очередь.</summary>
    public LegacyLaunchReceipt Submit(LegacyLaunchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request); request.Validate();
        byte[] serialized = JsonSerializer.SerializeToUtf8Bytes(request);
        if (serialized.Length > 262144) throw new LegacyLaunchException("LaunchPacketLimit");
        byte[] fingerprint = SHA256.HashData(serialized);
        lock (gate)
        {
            if (stopping) return Receipt(request, LegacyLaunchOutcome.ShuttingDown, "LaunchShuttingDown");
            var now = clock.GetUtcNow();
            if (request.IssuedAtUtc < now.AddMinutes(-2) || request.IssuedAtUtc > now.AddSeconds(10))
                return Receipt(request, LegacyLaunchOutcome.Expired, "LaunchExpired");
            if (seen.TryGetValue(request.RequestId, out var previous))
                return Receipt(request, CryptographicOperations.FixedTimeEquals(previous.Fingerprint, fingerprint) ? LegacyLaunchOutcome.Duplicate : LegacyLaunchOutcome.Refused,
                    CryptographicOperations.FixedTimeEquals(previous.Fingerprint, fingerprint) ? "LaunchDuplicate" : "LaunchIdentityConflict");
            foreach (var key in seen.Where(pair => pair.Value.Completion.Task.IsCompleted && pair.Value.Request.IssuedAtUtc < now.AddMinutes(-2)).Select(pair => pair.Key).ToArray()) seen.Remove(key);
            if (seen.Count >= 256) return Receipt(request, LegacyLaunchOutcome.Busy, "LaunchHistoryCapacity");
            var entry = new Entry(request, fingerprint, new(TaskCreationOptions.RunContinuationsAsynchronously));
            if (!queue.Writer.TryWrite(entry)) return Receipt(request, LegacyLaunchOutcome.Busy, "LaunchQueueCapacity");
            seen.Add(request.RequestId, entry);
            return Receipt(request, LegacyLaunchOutcome.Queued, "LaunchQueued");
        }
    }

    /// <summary>Наблюдает исходную квитанцию выполнения без новой отправки и повторения.</summary>
    public Task<LegacyLaunchReceipt> CompletionAsync(Guid requestId)
    { lock (gate) return seen.TryGetValue(requestId, out var entry) ? entry.Completion.Task : throw new KeyNotFoundException("Unknown launch request identity."); }
    /// <summary>Владелец интерфейса открывает начальный допуск после наблюдения фактической инициализации.</summary>
    public void MarkReady() { lock (gate) if (!stopping) ready.TrySetResult(); }
    /// <summary>Останавливает новые допуски и отменяет текущий обработчик; вызывающая сторона всё равно ожидает его фактического завершения.</summary>
    public void BeginShutdown()
    {
        lock (gate) { if (stopping) return; stopping = true; queue.Writer.TryComplete(); }
        lifetime.Cancel();
    }

    private async Task PumpAsync()
    {
        try
        {
            await ready.Task.WaitAsync(lifetime.Token).ConfigureAwait(false);
            await foreach (var entry in queue.Reader.ReadAllAsync(lifetime.Token).ConfigureAwait(false))
            {
                LegacyLaunchReceipt outcome;
                try
                {
                    if (clock.GetUtcNow() - entry.Request.IssuedAtUtc > TimeSpan.FromMinutes(2))
                        outcome = Receipt(entry.Request, LegacyLaunchOutcome.Expired, "LaunchExpiredBeforeDispatch");
                    else
                    {
                        outcome = Receipt(entry.Request, LegacyLaunchOutcome.Completed, "LaunchCompleted");
                        foreach (var command in entry.Request.Commands)
                        {
                            lifetime.Token.ThrowIfCancellationRequested();
                            var result = await execute(command, lifetime.Token).ConfigureAwait(false);
                            if (!Enum.IsDefined(result.Outcome) || result.IssueCode.Length is < 1 or > 100 ||
                                result.IssueCode.Any(character => !char.IsAsciiLetterOrDigit(character))) throw new LegacyLaunchException("LaunchConsumerReceiptInvalid");
                            outcome = result with { RequestId = entry.Request.RequestId };
                            if (outcome.Outcome is not (LegacyLaunchOutcome.Completed or LegacyLaunchOutcome.NoAction)) break;
                        }
                    }
                }
                catch (OperationCanceledException) when (lifetime.IsCancellationRequested)
                { outcome = Receipt(entry.Request, LegacyLaunchOutcome.ShuttingDown, "LaunchConsumerCancelled"); }
                catch (LegacyLaunchException failure)
                { outcome = Receipt(entry.Request, LegacyLaunchOutcome.Refused, failure.IssueCode); }
                catch (Exception failure)
                {
                    logger.LogWarning(new EventId(1062, "LaunchConsumerFailure"), "Launch consumer failed with {ExceptionType}", failure.GetType().Name);
                    outcome = Receipt(entry.Request, LegacyLaunchOutcome.Unknown, "LaunchConsumerOutcomeUnknown");
                }
                entry.Completion.TrySetResult(outcome);
                logger.LogInformation(new EventId(1061, "LaunchRequestCompleted"), "Launch request {OperationId} ended with {Outcome}; {IssueCode}", entry.Request.RequestId, outcome.Outcome, outcome.IssueCode);
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        finally
        {
            while (queue.Reader.TryRead(out var entry)) entry.Completion.TrySetResult(Receipt(entry.Request, LegacyLaunchOutcome.ShuttingDown, "LaunchNotDispatched"));
        }
    }
    private static LegacyLaunchReceipt Receipt(LegacyLaunchRequest request, LegacyLaunchOutcome outcome, string code) => new(request.RequestId, outcome, code);
    /// <summary>Дожидается того же цикла очереди и текущего обработчика до освобождения зависимостей.</summary>
    public async ValueTask DisposeAsync()
    { BeginShutdown(); await pump.ConfigureAwait(false); if (Interlocked.Exchange(ref disposed, 1) == 0) lifetime.Dispose(); }
}
