using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Сборка зависимостей заимствует общий журнал; допуск и публикация на границе имеют отдельных владельцев.</summary>
public static class SqlDiagnosticLogging
{
    /// <summary>Создаёт единственный сеанс запуска до подключения исполнителей SQL и собственного представления.</summary>
    public static SqlDiagnosticSession CreateSession(ILogger logger, DocViewLoggingOptions options, TimeProvider? clock = null)
        => new(value =>
        {
            var item = value.Diagnostic;
            logger.LogError(new EventId(1095, "SqlDiagnostic"),
                "SQL {DatabaseKey} {FailureKind} during {Operation} ({CommandType}); code {Number}, state {State}, severity {Severity}: {DiagnosticReason}; suppressed {SuppressedCount}; fingerprint {DiagnosticFingerprint}",
                item.DatabaseKey, item.Kind, item.Operation, item.CommandType, item.Number, item.State, item.Severity,
                item.Reason, value.Suppressed, value.Fingerprint);
        }, DiagnosticText.Protect, options.ShowSqlNotifications, clock, disableAnonymization: options.DisableAnonymization);
}
