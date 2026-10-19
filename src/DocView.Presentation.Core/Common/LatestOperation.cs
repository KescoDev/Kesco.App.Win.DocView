namespace DocView.Presentation.Core;

/// <summary>Владеет одной активной загрузкой и отменяет вытесненные запросы; устаревшее завершение не может обновить состояние представления.</summary>
/// <remarks>
/// Used separately for navigation, metadata and image preview. The gate bounds adapter concurrency to one per slot.
/// New requests cancel the preceding queued/active request; providers that ignore cancellation still
/// cannot overwrite a newer selection. RunAsync captures the caller's context for callbacks.
/// Callers await every returned Task. Disposal cancels and waits for the active operation before closing.
/// </remarks>
public sealed class LatestOperation : IAsyncDisposable
{
    // Protects revision/current-source ownership across completion and replacement.
    private readonly object sync = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    private CancellationTokenSource? current;
    private long revision;
    private bool closed;

    /// <summary>Отменяет текущую операцию и делает недействительным даже результат поставщика, игнорирующего отмену.</summary>
    public void Cancel()
    {
        lock (sync) { revision++; current?.Cancel(); }
    }

    /// <summary>Делает активного поставщика недействительным и наблюдает его без закрытия места запроса, позволяя возобновление после отказа ухода.</summary>
    public async Task CancelAndDrainAsync(CancellationToken token = default)
    {
        Cancel();
        await gate.WaitAsync(token);
        gate.Release();
    }

    /// <summary>Выполняет запрос и сообщает только ещё актуальный результат; необязательная отмена фазы владельца также делает поздние результаты недействительными без сообщения ошибки.</summary>
    public async Task RunAsync<T>(Func<CancellationToken, Task<T>> load, Action<T> apply,
        Action<Exception> failed, Action<bool> busy, CancellationToken cancellationToken = default)
    {
        CancellationTokenSource source;
        long version;
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            current?.Cancel();
            source = current = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            version = ++revision;
        }
        using (source)
        {
            bool acquired = false;
            busy(true);
            try
            {
                await gate.WaitAsync(source.Token);
                acquired = true;
                source.Token.ThrowIfCancellationRequested();
                var result = await load(source.Token);
                lock (sync) { if (!closed && version == revision && !source.IsCancellationRequested) apply(result); }
            }
            catch (OperationCanceledException) when (source.IsCancellationRequested) { }
            catch (Exception error) { lock (sync) { if (!closed && version == revision) failed(error); } }
            finally
            {
                if (acquired) gate.Release();
                lock (sync)
                {
                    if (ReferenceEquals(current, source)) { current = null; busy(false); }
                }
            }
        }
    }

    /// <summary>Отклоняет новые запросы, делает завершения недействительными и асинхронно ждёт завершения активного поставщика.</summary>
    public async ValueTask DisposeAsync()
    {
        lock (sync) { if (closed) return; closed = true; revision++; current?.Cancel(); }
        await gate.WaitAsync();
        gate.Release();
        // WaitHandle не выделяется. Сохраняем управляемый барьер действительным для уже отменённых продолжений очереди.
    }
}
