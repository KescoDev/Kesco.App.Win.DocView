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
        // Console snapshots are captured by the provider before its closed file projection.
        // Applying erasure in the factory would irreversibly erase the authorized live projection.
        builder.Services.AddSingleton<IRedactorProvider>(NullRedactorProvider.Instance);
        // Generated classified events require an explicit pass-through provider in readable mode;
        // simply omitting EnableRedaction silently erases their values in the generated fallback.
        builder.EnableRedaction(redaction => redaction.ApplyDiscriminator = false);
        builder.SetMinimumLevel(LogLevel.Trace).AddProvider(sink);
    });
}
