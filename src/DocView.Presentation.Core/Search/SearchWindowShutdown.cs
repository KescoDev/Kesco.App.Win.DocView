namespace DocView.Presentation.Core;

/// <summary>Владеет одним ожиданием завершения окна поиска; окончание очистки не заменяет фактическое событие Closed.</summary>
/// <remarks>All calls use the presentation context. The View supplies a dispatcher queue that must defer its
/// callback until the current closing callback has returned. This service has no UI-framework dependencies.
/// Repeated close/owner-close share one drain. Cleanup failures are observed by Completion only after Closed.</remarks>
public sealed class SearchWindowShutdown(Func<Task> cleanup, Action<Action> enqueue, Action close)
{
    private readonly TaskCompletionSource completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Exception? failure;
    private bool allowClose, actuallyClosed, drained;
    /// <summary>После установки представление отклоняет ввод и не начинает новую собственную работу.</summary>
    public bool IsClosing { get; private set; }
    /// <summary>Фактическое закрытие и результат единственного собственного ожидания завершения.</summary>
    public Task Completion => completion.Task;
    /// <summary>Наблюдаемая задача ожидания завершения и планирования для диагностики закрытия и детерминированных тестов.</summary>
    public Task Drain { get; private set; } = Task.CompletedTask;
    /// <summary>Возвращает допустимость текущего закрытия среды; первый запрос всегда отменяет его.</summary>
    public bool RequestClose()
    {
        if (allowClose) return true;
        if (!IsClosing) { IsClosing = true; Drain = DrainAsync(); }
        return false;
    }
    private async Task DrainAsync()
    {
        try { await cleanup(); }
        catch (Exception error) { failure = error; }
        drained = true;
        if (actuallyClosed) { Complete(); return; }
        // Ставим в очередь даже при синхронной очистке: WPF отклоняет Close внутри OnClosing.
        enqueue(() => { allowClose = true; if (!actuallyClosed) close(); });
    }
    /// <summary>Вызывается только фактическим событием Closed среды после разрешения окончательного закрытия из очереди.</summary>
    public void NotifyClosed()
    {
        actuallyClosed = true;
        // Некоторые библиотеки закрывают принадлежащие окна без отменяемого вызова Closing.
        // Всё равно дожидаемся завершения один раз и оставляем завершение владельца ожидающим до конца очистки.
        if (!IsClosing) { IsClosing = true; Drain = DrainAsync(); }
        if (drained) Complete();
    }
    private void Complete()
    {
        if (failure is null) completion.TrySetResult();
        else completion.TrySetException(failure);
    }
    /// <summary>Последовательно пытается выполнить каждую независимую собственную очистку и сообщает все ошибки после всех попыток.</summary>
    public static async Task DrainAllAsync(params Func<Task>[] operations)
    {
        var failures = new List<Exception>();
        foreach (var operation in operations)
        {
            try { await operation(); }
            catch (Exception error) { failures.Add(error); }
        }
        if (failures.Count > 0) throw new AggregateException(failures);
    }
}
