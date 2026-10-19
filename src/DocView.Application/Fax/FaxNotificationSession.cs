namespace DocView.Application;

/// <summary>Исходное уведомление UDP12 об устаревании числовой папки; GUID в передаваемые данные не добавляется.</summary>
public sealed class FaxNotificationSession : IDisposable
{
    private readonly object sync = new();
    private readonly int folderId;
    private bool closed;
    /// <summary>Фиксирует одну разрешённую папку. Уведомления об устаревании не дают полномочий изменения.</summary>
    public FaxNotificationSession(int folderId)
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(folderId); this.folderId = folderId; }
    /// <summary>Короткий наблюдатель планирует ограниченное отложенное обновление в собственном контексте представления.</summary>
    public event Action? Invalidated;
    /// <summary>Принимает разобранные числовые условие и папку; посторонние, неверные и запоздавшие пакеты игнорирует.</summary>
    public void Notify(int messageType, int folder)
    {
        lock (sync)
        {
            if (closed || messageType != 12 || folder != folderId) return;
            try { Invalidated?.Invoke(); } catch { /* Подсказка здесь никогда не запускает запись. */ }
        }
    }
    /// <summary>Закрывает допуск и освобождает ссылки наблюдателей; не завершает внешние процессы и транспорт.</summary>
    public void Dispose() { lock (sync) { closed = true; Invalidated = null; } }
}
