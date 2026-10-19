using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Infrastructure;

/// <summary>Однократная передача готового асинхронного дескриптора чтения и независимого удержания чтения существующего владельца источника.</summary>
/// <remarks>Created only by the sealed B13 provider; future infrastructure bridge passes the constructor callback
/// its handle/length/release function without a path, reflection, a second store or a reference to B14 contracts.
/// Before transfer this object owns stream/hold and observed cancellation cleanup; after transfer the consumer owns
/// stream close and invokes the hold callback separately. Dispose after transfer never closes a consumer's handle.
/// Failure retries only unreleased steps; no source or published target is deleted here.</remarks>
internal sealed class FinishedDocumentSaveArtifactBorrow : IAsyncDisposable
{
    private readonly FileStream stream;
    private readonly Func<CancellationToken, ValueTask> releaseHold;
    private readonly CancellationToken[] cancellation;
    private readonly ILogger logger;
    private readonly Guid diagnosticRequest = Guid.NewGuid();
    private readonly Guid diagnosticItem;
    // Protects atomic transfer versus cancellation/dispose and the one observed pre-transfer cleanup task.
    private readonly object stateSync = new();
    // Serializes independent hold release/retry, including release attempted by pre-transfer cleanup.
    private readonly SemaphoreSlim holdGate = new(1, 1);
    private readonly List<CancellationTokenRegistration> registrations = [];
    private Task? cleanup;
    private bool transferred, constructing, streamReleased, holdReleased, cleanupFailureObserved;

    /// <summary>Готовая точная длина байтов, зафиксированная поставщиком под защитой; её чтение не выполняет ввод-вывод.</summary>
    internal long Length { get; }

    /// <summary>Принимает владение только после проверки скалярного контракта дескриптора; при ошибке конструктора ресурсы остаются у вызывающей стороны.</summary>
    internal FinishedDocumentSaveArtifactBorrow(FileStream stream, long length,
        Func<CancellationToken, ValueTask> releaseHold, CancellationToken[] cancellation, ILogger? logger = null, Guid diagnosticItem = default)
    {
        ArgumentNullException.ThrowIfNull(stream); ArgumentNullException.ThrowIfNull(releaseHold); ArgumentNullException.ThrowIfNull(cancellation);
        if (!stream.IsAsync || !stream.CanRead || stream.CanWrite || !stream.CanSeek || length <= 0)
            throw new ArgumentException("A finished async read-only handle is required.");
        this.stream = stream; this.releaseHold = releaseHold; this.cancellation = cancellation.ToArray(); Length = length;
        this.logger = logger ?? NullLogger.Instance;
        this.diagnosticItem = diagnosticItem;
        Trace("AcquireHold", "Acquired");
        lock (stateSync)
            foreach (var token in this.cancellation)
                if (token.CanBeCanceled) registrations.Add(token.UnsafeRegister(static state =>
                {
                    var owner = (FinishedDocumentSaveArtifactBorrow)state!;
                    lock (owner.stateSync) { if (!owner.transferred && !owner.constructing) owner.BeginCleanupUnderLock(); }
                }, this));
    }

    /// <summary>Атомарно передаёт дескриптор, точную длину и обработчик освобождения удержания одному доверенному синхронному конструктору.</summary>
    /// <remarks>Callback must be short, perform no I/O/await and not call this owner recursively. Its failure/null
    /// transfers nothing: caller must await DisposeAsync. Successful consumer owns the handle; this wrapper's Dispose
    /// becomes a no-op. Cancellation before the commit point refuses transfer and starts owned cleanup.</remarks>
    internal T Transfer<T>(Func<FileStream, long, Func<CancellationToken, ValueTask>, T> construct) where T : class
    {
        ArgumentNullException.ThrowIfNull(construct);
        lock (stateSync)
        {
            if (transferred || constructing || cleanup is not null) throw new InvalidOperationException("Finished artifact transfer is unavailable.");
            var cancelled = cancellation.FirstOrDefault(token => token.IsCancellationRequested);
            if (cancelled.IsCancellationRequested) { BeginCleanupUnderLock(); throw new OperationCanceledException(cancelled); }
            constructing = true;
            try
            {
                T consumer;
                try { consumer = construct(stream, Length, ReleaseTransferredHoldAsync) ?? throw new InvalidOperationException(); }
                catch (Exception error) { Trace("ConstructConsumer", "Failed", error); throw new InvalidOperationException("Finished artifact consumer construction did not complete."); }
                // Отмена и освобождение не могут вмешаться, пока этот короткий конструктор закрепляет владение.
                transferred = true; ForgetRegistrationsUnderLock(); Trace("Transfer", "Transferred"); return consumer;
            }
            finally
            {
                constructing = false;
                if (!transferred && cancellation.Any(token => token.IsCancellationRequested)) BeginCleanupUnderLock();
            }
        }
    }

    /// <summary>Наблюдает отмену и очистку до передачи либо повторяет их независимые неуспешные шаги; переданный поток не забирает обратно.</summary>
    public ValueTask DisposeAsync()
    {
        lock (stateSync)
        {
            if (constructing) throw new InvalidOperationException("Cannot close during the transfer constructor.");
            return transferred ? ValueTask.CompletedTask : ObserveCleanupAsync(BeginCleanupUnderLock(allowRetry: true));
        }
    }

    /// <summary>Запускает не более одной наблюдаемой попытки закрытия; неуспешная попытка остаётся повторяемой у того же владельца.</summary>
    private Task BeginCleanupUnderLock(bool allowRetry = false)
    {
        if (cleanup is null || allowRetry && cleanup.IsFaulted && cleanupFailureObserved)
        {
            cleanupFailureObserved = false; cleanup = Task.Run(CleanupBeforeTransferAsync);
        }
        return cleanup;
    }

    /// <summary>Сообщает ошибку автоматического закрытия до следующего явного повтора; обработчики отмены не скрывают её повторными попытками.</summary>
    private async ValueTask ObserveCleanupAsync(Task attempt)
    {
        try { await attempt.ConfigureAwait(false); }
        catch
        {
            lock (stateSync) { if (ReferenceEquals(cleanup, attempt)) cleanupFailureObserved = true; }
            throw;
        }
    }

    /// <summary>Завершает владение регистрацией и независимо пытается освободить поток и удержание, сохраняя ошибки для явного повтора.</summary>
    private async Task CleanupBeforeTransferAsync()
    {
        lock (stateSync) ForgetRegistrationsUnderLock();
        bool failed = false;
        if (!streamReleased)
        {
            try { await stream.DisposeAsync().ConfigureAwait(false); streamReleased = true; }
            catch (Exception error) { failed = true; Trace("CloseHeldStream", "CleanupRequired", error); }
        }
        try { await ReleaseOwnerHoldAsync(CancellationToken.None).ConfigureAwait(false); }
        catch { failed = true; }
        if (failed) throw new IOException("Finished artifact cleanup is incomplete; retain this owner and retry release.");
        Trace("ReleaseCapture", "Released");
    }

    /// <summary>Однократно освобождает только существующее удержание владельца; потребитель независимо закрывает собственный поток.</summary>
    /// <remarks>No filesystem I/O or delete. Cancellation refuses this release attempt without losing the callback;
    /// a later explicit call retries. Consumer must not release its hold while still needing the source lifetime.</remarks>
    private async ValueTask ReleaseOwnerHoldAsync(CancellationToken token)
    {
        await holdGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (holdReleased) return;
            try { await releaseHold(token).ConfigureAwait(false); holdReleased = true; Trace("ReleaseHeldArtifact", "Released"); }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception error) { Trace("ReleaseHeldArtifact", "CleanupRequired", error); throw new IOException("Finished artifact owner hold was not released."); }
        }
        finally { holdGate.Release(); }
    }

    /// <summary>Отклоняет обработчики неуспешного или ещё выполняющегося конструктора; только успешная передача даёт потребителю ответственность освобождения.</summary>
    private ValueTask ReleaseTransferredHoldAsync(CancellationToken token)
    {
        lock (stateSync)
            if (!transferred) throw new InvalidOperationException("Finished artifact owner hold has not transferred.");
        return ReleaseOwnerHoldAsync(token);
    }

    /// <summary>Снимает регистрацию без синхронного ожидания обработчика отмены; конкурирующий обработчик наблюдает зафиксированное состояние.</summary>
    private void ForgetRegistrationsUnderLock()
    {
        foreach (var registration in registrations) registration.Unregister();
        registrations.Clear();
    }

    /// <summary>Связывает даже вызванную отменой очистку с исходным получением без раскрытия дескрипторов источника и путей.</summary>
    private void Trace(string step, string outcome, Exception? error = null)
    {
        try
        {
            logger.Log(error is null ? LogLevel.Information : error is OperationCanceledException ? LogLevel.Warning : LogLevel.Error,
                new EventId(error is null ? 2422 : 2423, error is null ? "FinishedArtifactHoldPhase" : "FinishedArtifactHoldFailure"), error,
                "Finished artifact hold {RequestId} item {ItemId} {Step} ended with {Outcome}", diagnosticRequest, diagnosticItem, step, outcome);
        }
        catch { /* Общий приёмник не может повлиять на однократную передачу и повтор очистки. */ }
    }
}
