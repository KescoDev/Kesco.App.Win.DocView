using DocView.Domain;

namespace DocView.Application;

/// <summary>Последовательный владелец приложения для намерения однократной отправки, устойчивого барьера и явной сверки.</summary>
/// <remarks>Used by B15/B16/B18 consumers, not a renderer/artifact store. One admitted action, immediate Busy,
/// no retries, caller cancellation linked to a finite deadline. All dependency work is awaited to completion;
/// production adapters must isolate uncooperative native work under their independent supervisor. Preparation
/// owns all sources; dispatch starts only after every preparation/audit/right check succeeds. Receipt loss after
/// the barrier is Unknown. Cleanup failure retains the preparation for explicit retry and closes admission.
/// Composition owns the coordinator and its private journal for application lifetime.</remarks>
public sealed class DeliveryCoordinator(IDeliveryAttemptStore store, TimeSpan? timeout = null) : IAsyncDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1); // Serializes journal barriers, dispatch, reconciliation and close.
    private readonly CancellationTokenSource lifetime = new();
    private readonly TimeSpan limit = ValidateTimeout(timeout);
    private IPreparedDelivery? retained;
    private bool closed;

    /// <summary>Отправляет одни неизменные исходные данные. Повторный идентификатор читает исходный результат, не вызывая отправку второй раз.</summary>
    /// <remarks>Fingerprint is computed by each typed workflow over its exact request, excluding no effectful option.
    /// prepare transfers ownership only on success; a throwing producer cleans its own resources. submit must
    /// release all transport access before returning. Cancellation after acceptance preserves its receipt.</remarks>
    public async Task<DeliveryReceipt> SendAsync(Guid id, string fingerprint,
        Func<CancellationToken, ValueTask<IPreparedDelivery>> prepare,
        Func<IPreparedDelivery, CancellationToken, ValueTask<DeliveryReceipt>> submit, CancellationToken token)
    {
        if (id == Guid.Empty || fingerprint is null || fingerprint.Length != 64 || !fingerprint.All(Uri.IsHexDigit))
            return new(id, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, CancellationToken.None).ConfigureAwait(false)) return new(id, DeliveryState.NotStarted, DeliveryIssue.Busy);
        try
        {
            using var deadline = new DocView.Application.DatabaseAwareDeadline(limit);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, deadline.Token);
            DeliveryAttempt? attempt = null; bool dispatched = false; DeliveryReceipt result;
            try
            {
                if (closed || retained is not null) return new(id, DeliveryState.NotStarted, DeliveryIssue.Unavailable);
                linked.Token.ThrowIfCancellationRequested();
                var previous = await store.ReadAsync(id, linked.Token).ConfigureAwait(false);
                if (previous is not null)
                    return previous.Fingerprint == fingerprint ? Previous(previous) : new(id, DeliveryState.NotStarted, DeliveryIssue.Invalid);
                attempt = new(id, fingerprint, false, null);
                if (!await store.CreateAsync(attempt, linked.Token).ConfigureAwait(false)) return new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
                retained = await prepare(linked.Token).ConfigureAwait(false) ?? throw new DeliveryRefusalException(DeliveryIssue.PreparationFailed);
                if (retained.PreparationIssue != DeliveryIssue.None) throw new DeliveryRefusalException(retained.PreparationIssue);
                linked.Token.ThrowIfCancellationRequested();
                var barrier = attempt with { Dispatched = true };
                if (!await store.ReplaceAsync(attempt, barrier, linked.Token).ConfigureAwait(false)) throw new DeliveryRefusalException(DeliveryIssue.AuditFailed);
                attempt = barrier; dispatched = true;
                linked.Token.ThrowIfCancellationRequested();
                var reply = await submit(retained, linked.Token).ConfigureAwait(false);
                result = reply is not null && reply.IsValidFor(id) ? reply : new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
            }
            catch (DeliveryRefusalException refusal)
            { result = new(id, dispatched ? DeliveryState.Unknown : DeliveryState.NotStarted, dispatched ? DeliveryIssue.Unconfirmed : refusal.Issue); }
            catch (OperationCanceledException)
            { result = new(id, dispatched ? DeliveryState.Unknown : DeliveryState.NotStarted, dispatched ? DeliveryIssue.Unconfirmed : deadline.IsCancellationRequested ? DeliveryIssue.TimedOut : DeliveryIssue.Cancelled); }
            catch
            { result = new(id, dispatched ? DeliveryState.Unknown : DeliveryState.NotStarted, dispatched ? DeliveryIssue.Unconfirmed : DeliveryIssue.Unavailable); }
            {
                using var completion = new DocView.Application.DatabaseAwareDeadline(TimeSpan.FromSeconds(5));
                if (attempt is not null)
                {
                    try
                    {
                        if (!await store.ReplaceAsync(attempt, attempt with { Receipt = result }, completion.Token).ConfigureAwait(false) && result.State != DeliveryState.Accepted)
                            result = new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
                    }
                    catch { if (result.State != DeliveryState.Accepted) result = new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
                }
                if (!await ReleaseRetainedAsync().ConfigureAwait(false))
                    result = result with { Issue = DeliveryIssue.CleanupFailed };
                return result;
            }
        }
        finally { gate.Release(); }
    }

    /// <summary>Запрашивает отправленное намерение без подготовки источников и повторения внешней отправки.</summary>
    public async Task<DeliveryReceipt> ReconcileAsync(Guid id,
        Func<CancellationToken, ValueTask<DeliveryReceipt>> query, CancellationToken token)
    {
        if (id == Guid.Empty) return new(id, DeliveryState.NotStarted, DeliveryIssue.Invalid);
        if (!await gate.WaitAsync(0, CancellationToken.None).ConfigureAwait(false)) return new(id, DeliveryState.Unknown, DeliveryIssue.Busy);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(limit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, deadline.Token);
        try
        {
            if (closed) return new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
            var attempt = await store.ReadAsync(id, linked.Token).ConfigureAwait(false);
            if (attempt is null || !attempt.Dispatched) return new(id, DeliveryState.NotStarted, DeliveryIssue.AlreadyAttempted);
            if (attempt.Receipt?.State == DeliveryState.Accepted) return WithCleanup(attempt.Receipt);
            var receipt = await query(linked.Token).ConfigureAwait(false);
            if (!receipt.IsValidFor(id) || receipt.State != DeliveryState.Accepted) return WithCleanup(new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed));
            await store.ReplaceAsync(attempt, attempt with { Receipt = receipt }, linked.Token).ConfigureAwait(false);
            return WithCleanup(receipt);
        }
        catch { return new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed); }
        finally { gate.Release(); }

        DeliveryReceipt WithCleanup(DeliveryReceipt receipt) => retained is null ? receipt : receipt with { Issue = DeliveryIssue.CleanupFailed };
    }

    /// <summary>Сверяет точное получение с необязательным окончательным подтверждением исходного исполнителя. Явно повторяет сохранённую очистку источника; ошибка устойчивой условной записи не допускает новое намерение пользователя.</summary>
    public async Task<DeliveryReceipt> ReconcileVerifiedAsync(Guid id, string fingerprint,
        Func<CancellationToken, ValueTask<DeliveryReconciliation>> query, CancellationToken token, string? authority = null)
    {
        if (id == Guid.Empty || fingerprint is null || fingerprint.Length != 64 || !fingerprint.All(char.IsAsciiHexDigit))
            return new(id, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);
        if (!await gate.WaitAsync(0, CancellationToken.None).ConfigureAwait(false)) return new(id, DeliveryState.Unknown, DeliveryIssue.Busy);
        using var deadline = new DocView.Application.DatabaseAwareDeadline(limit);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, lifetime.Token, deadline.Token);
        try
        {
            if (closed) return Unknown();
            var attempt = await store.ReadAsync(id, linked.Token).ConfigureAwait(false);
            if (attempt is null || attempt.Fingerprint != fingerprint) return Unknown();
            if (attempt.VerifiedNotStarted && (authority is null || attempt.TerminalAuthority != authority)) return Unknown();
            // Удержание источников независимо от неопределённости рабочего результата. Это явное действие владеет очисткой даже
            // при возможности исходного производителя вернуть только Unknown; очистка никогда не меняет рабочий результат.
            await ReleaseRetainedAsync().ConfigureAwait(false);
            if (!attempt.Dispatched) return WithCleanup(Previous(attempt));
            if (attempt.Receipt is { } terminal && (terminal.State == DeliveryState.Accepted ||
                attempt.VerifiedNotStarted && terminal.State == DeliveryState.NotStarted && terminal.Issue != DeliveryIssue.CleanupFailed))
                return WithCleanup(terminal);
            var observed = await query(linked.Token).ConfigureAwait(false);
            var receipt = observed.Receipt;
            bool verified = receipt is { State: DeliveryState.NotStarted } &&
                observed.TerminalEvidence is { } proof && proof.IntentId == id && proof.Fingerprint == fingerprint &&
                authority is { Length: > 0 and <= 128 } && proof.Authority == authority && authority.All(c => char.IsAsciiLetterOrDigit(c) || c is ':' or '-' or '/');
            if (receipt is null || !receipt.IsValidFor(id) || receipt.State != DeliveryState.Accepted && !verified)
                return WithCleanup(Unknown(receipt?.Issue == DeliveryIssue.CleanupFailed));
            if (attempt.VerifiedNotStarted && !verified) return WithCleanup(Unknown(true));
            if (!await store.ReplaceAsync(attempt, attempt with { Receipt = receipt, VerifiedNotStarted = verified, TerminalAuthority = verified ? authority : null }, linked.Token).ConfigureAwait(false))
                return WithCleanup(Unknown(receipt.Issue == DeliveryIssue.CleanupFailed));
            return WithCleanup(receipt);
        }
        catch { return WithCleanup(Unknown()); }
        finally { gate.Release(); }

        DeliveryReceipt Unknown(bool cleanup = false) => new(id, DeliveryState.Unknown, cleanup ? DeliveryIssue.CleanupFailed : DeliveryIssue.Unconfirmed);
        DeliveryReceipt WithCleanup(DeliveryReceipt receipt) => retained is null ? receipt : receipt with { Issue = DeliveryIssue.CleanupFailed };
    }

    /// <summary>Повторяет только незавершённое освобождение ресурсов, но не отправку, запись намерения в журнал и предметные действия.</summary>
    public async Task<bool> RetryCleanupAsync()
    {
        if (!await gate.WaitAsync(0).ConfigureAwait(false)) return false;
        try { return await ReleaseRetainedAsync().ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    private static DeliveryReceipt Previous(DeliveryAttempt attempt) => attempt.Receipt ??
        new(attempt.IntentId, DeliveryState.Unknown, DeliveryIssue.Unconfirmed);

    private static TimeSpan ValidateTimeout(TimeSpan? timeout)
    {
        var value = timeout ?? TimeSpan.FromMinutes(2);
        return value > TimeSpan.Zero && value <= TimeSpan.FromMinutes(5) ? value : throw new ArgumentOutOfRangeException(nameof(timeout));
    }

    private async Task<bool> ReleaseRetainedAsync()
    {
        if (retained is null) return true;
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try { await retained.ReleaseAsync(cleanup.Token).ConfigureAwait(false); retained = null; return true; }
        catch { return false; }
    }

    /// <summary>Закрывает допуск, отменяет активный вызов и дожидается его, затем наблюдает освобождение всех переданных источников.</summary>
    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel(); await gate.WaitAsync().ConfigureAwait(false);
        try { closed = true; if (!await ReleaseRetainedAsync().ConfigureAwait(false)) throw new IOException("Delivery cleanup is incomplete."); }
        finally { gate.Release(); }
    }
}
