namespace DocView.Application;

/// <summary>Ограничивает время вне БД; фактические фазы SQL сохраняют самостоятельные сроки команд и соединения.</summary>
/// <remarks>SQL admission suspends only registered automatic timers, never caller/lifetime cancellation.
/// Remaining non-SQL time resumes after resource cleanup. Ordinary codec/browser/IPC timers are unchanged.
/// This additive scope lets nested application budgets exclude the same SQL phase without changing database APIs.</remarks>
public sealed class DatabaseAwareDeadline : IDisposable
{
    /// <summary>Время ожидания выполнения SQL по умолчанию, независимое от установления соединения.</summary>
    public const int CommandTimeoutSeconds = 120;
    private static readonly AsyncLocal<DatabaseAwareDeadline?> Ambient = new();
    private readonly DatabaseAwareDeadline? parent;
    private readonly TimeProvider clock;
    private readonly object sync = new();
    private readonly CancellationTokenSource source = new();
    private readonly ITimer timer;
    private TimeSpan remaining;
    private long started;
    private int suspensions;
    private bool disposed, expired;
    /// <summary>Автоматический токен срока вне SQL; владелец операции отдельно связывает токены вызывающей стороны.</summary>
    public CancellationToken Token => source.Token;
    /// <summary>Признак истечения срока вне SQL.</summary>
    public bool IsCancellationRequested => source.IsCancellationRequested;
    /// <summary>Запускает ограниченный локальный отсчёт; владелец очереди может активировать зафиксированный контекст в обработчике.</summary>
    public DatabaseAwareDeadline(TimeSpan timeout, TimeProvider? timeProvider = null, bool activate = true)
    {
        if (timeout <= TimeSpan.Zero || timeout > TimeSpan.FromMilliseconds(uint.MaxValue - 1d)) throw new ArgumentOutOfRangeException(nameof(timeout));
        clock = timeProvider ?? TimeProvider.System; parent = Ambient.Value; remaining = timeout; started = clock.GetTimestamp();
        timer = clock.CreateTimer(Expire, null, timeout, Timeout.InfiniteTimeSpan);
        if (activate) Ambient.Value = this;
    }
    private void Expire(object? _)
    {
        lock (sync) { if (disposed || expired || suspensions != 0) return; expired = true; }
        try { source.Cancel(); } catch (ObjectDisposedException) { } catch (AggregateException) { /* Отмена по-прежнему достигает всех подписчиков; ошибка наблюдателя не может выйти в поток таймера. */ }
    }
    /// <summary>Активирует ранее зафиксированный срок очереди в текущем асинхронном потоке и восстанавливает предыдущий при выходе.</summary>
    public IDisposable Activate()
    { var previous = Ambient.Value; Ambient.Value = this; return new Restore(previous); }
    /// <summary>Вызывается исполнителем до допуска SQL; все зарегистрированные родительские таймеры возобновляются после фактического освобождения SQL-ресурсов.</summary>
    public static IDisposable SuspendForDatabase()
    {
        var scopes = new List<DatabaseAwareDeadline>();
        for (var current = Ambient.Value; current is not null; current = current.parent)
        {
            lock (current.sync)
            {
                if (current.disposed || current.expired) continue;
                if (current.suspensions++ == 0)
                {
                    current.remaining -= current.clock.GetElapsedTime(current.started);
                    current.timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
                }
                scopes.Add(current);
            }
        }
        return new Resume(scopes);
    }
    private void ResumeTimer()
    {
        bool cancel = false;
        lock (sync)
        {
            if (--suspensions != 0 || disposed || expired) return;
            if (remaining <= TimeSpan.Zero) { expired = true; cancel = true; }
            else { started = clock.GetTimestamp(); timer.Change(remaining, Timeout.InfiniteTimeSpan); }
        }
        if (cancel) try { source.Cancel(); } catch (ObjectDisposedException) { } catch (AggregateException) { }
    }
    /// <summary>Останавливает этот таймер; не отменяет отдельный срок жизни пользователя и другие операции.</summary>
    public void Dispose()
    {
        lock (sync) { if (disposed) return; disposed = true; timer.Dispose(); }
        if (ReferenceEquals(Ambient.Value, this)) Ambient.Value = parent;
        source.Dispose();
    }
    private sealed class Restore(DatabaseAwareDeadline? previous) : IDisposable
    { public void Dispose() => Ambient.Value = previous; }
    private sealed class Resume(List<DatabaseAwareDeadline> scopes) : IDisposable
    {
        private int released;
        public void Dispose() { if (Interlocked.Exchange(ref released, 1) != 0) return; foreach (var scope in scopes) scope.ResumeTimer(); }
    }
}
