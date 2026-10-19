namespace DocView.Application;

/// <summary>Конечный сигнал; готовность означает фактически видимое интерактивное основное содержимое, а не создание конструктора или дескриптора.</summary>
public enum StartupSplashCompletion
{
    /// <summary>Основное содержимое отрисовано и может принимать действия либо показывать собственное пустое состояние, ошибку или загрузку.</summary>
    MainReady,
    /// <summary>Неустранимая ошибка запуска до появления интерактивного основного окна.</summary>
    FatalError,
    /// <summary>Запуск отменён.</summary>
    Cancelled,
    /// <summary>Завершение приложения или Dispatcher.</summary>
    Shutdown
}

/// <summary>Единственный показ начальной заставки интерактивного основного окна под управлением запуска. Перенаправленные, вспомогательные и безоконные запуски его не создают.</summary>
public interface IStartupSplashLifecycle : IAsyncDisposable
{
    /// <summary>Ожидает фактическую первую отрисовку до тяжёлой инициализации конфигурации, SQL и вспомогательных процессов. Синхронное ожидание в интерфейсе запрещено.</summary>
    Task PresentAsync(CancellationToken token);
    /// <summary>Обновляет ограниченную подпись RU, EN или ET после получения достоверной локали.</summary>
    Task UpdateLanguageAsync(string? language);
    /// <summary>Закрывает и освобождает немедленно и идемпотентно; без искусственного минимального интервала и признания истечения срока успехом.</summary>
    Task CompleteAsync(StartupSplashCompletion completion);
}
