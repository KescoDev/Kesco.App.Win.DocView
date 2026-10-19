using System.Runtime.ExceptionServices;

namespace DocView.Presentation.Core;

/// <summary>Закрывает существующее дочернее окно после его ожидающего завершения, не пропуская событие Closed в ходе завершения.</summary>
/// <remarks>The adapter subscribes to Closed at child creation, before invoking FinishAndCloseAsync.
/// Presentation-context calls share one finish. A child already closed is never closed again.
/// Optional reconciliation releases the caller's editor state once after actual Closed, even when finish failed.</remarks>
public sealed class OwnedChildWindowClosure(Func<Task> finish, Action close, Func<Task>? reconcile = null)
{
    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? finishing;

    /// <summary>Фактическое событие Closed среды, независимое от ожидающего завершения дочернего окна.</summary>
    public Task Closed => closed.Task;

    /// <summary>Вызывается ранней синхронной подпиской адаптера на Closed.</summary>
    public void NotifyClosed() => closed.TrySetResult();

    /// <summary>Одно завершение с последующим фактическим закрытием при необходимости, включая ошибочный исход завершения.</summary>
    public Task FinishAndCloseAsync() => finishing ??= FinishCoreAsync();

    private async Task FinishCoreAsync()
    {
        Exception? failure = null;
        try { await finish(); } catch (Exception error) { failure = error; }
        if (!closed.Task.IsCompleted) close();
        await closed.Task;
        try { if (reconcile is not null) await reconcile(); }
        catch (Exception error)
        {
            if (failure is null) failure = error;
            else if (!ReferenceEquals(failure, error)) failure = new AggregateException(failure, error);
        }
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
