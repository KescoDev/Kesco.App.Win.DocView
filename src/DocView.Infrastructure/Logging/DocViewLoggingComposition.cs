using DocView.Application;
using Microsoft.Extensions.Compliance.Redaction;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Единое подключение журналирования приложения: стандартная классификация и скрытие данных .NET перед общим поставщиком.</summary>
/// <remarks>Called by Program before WPF and by contract tests. Does not activate telemetry network exporters,
/// sampling, extra buffering, timers or raw exception enrichment. Confidential/personal/unknown classifications
/// use the standard erasing redactor, then the provider's closed safe-field contracts protect ordinary legacy
/// ILogger calls and scopes. File/console/mail therefore share the same redacted producer snapshot.</remarks>
public static class DocViewLoggingComposition
{
    /// <summary>Создаёт собственную стандартную фабрику; вызывающая сторона также ожидает ограниченное завершение приёмника вне интерфейса.</summary>
    public static ILoggerFactory CreateFactory(JsonFileLoggerProvider sink) => LoggerFactory.Create(builder =>
    {
        // Снимки консоли фиксируются поставщиком до его закрытого файлового представления.
        // Удаление данных в фабрике необратимо очистило бы разрешённое действующее представление.
        builder.Services.AddSingleton<IRedactorProvider>(NullRedactorProvider.Instance);
        // Созданные классифицированные события требуют явного пропускающего поставщика в читаемом режиме;
        // простое отсутствие EnableRedaction неявно удаляет их значения в созданном запасном пути.
        builder.EnableRedaction(redaction => redaction.ApplyDiscriminator = false);
        builder.SetMinimumLevel(LogLevel.Trace).AddProvider(sink);
    });
}
