using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Типизированные диагностические контракты начальных правил и результатов технических адаптеров без конфигурации, аргументов и текста документа.</summary>
/// <remarks>Used by Program composition and the one-shot imaging transport. Generated methods retain standard ILogger/EventId semantics
/// and are covered by the common classification/redaction pipeline. Business events follow the same approach
/// in their owning Application module, without referencing Infrastructure.</remarks>
public static partial class RuntimeDiagnosticEvents
{
    /// <summary>Записывает несекретные действующие правила журнала без каталога и исходной конфигурации.</summary>
    [LoggerMessage(1007, LogLevel.Information, "Logging startup policy: default level {MinimumLevel}, retention days {RetentionDays}, size rolling {SizeRolling}, debug console {DebugConsole}, console available {ConsoleAvailable}")]
    public static partial void LoggingPolicy(ILogger logger, string minimumLevel, int retentionDays, bool sizeRolling, bool debugConsole, bool consoleAvailable);
    /// <summary>Подтверждает сбор диагностики; включение не расширяет правила конфиденциальности.</summary>
    [LoggerMessage(1008, LogLevel.Debug, "Diagnostic logging active; console enabled {DebugConsole}")]
    public static partial void DiagnosticEnabled(ILogger logger, bool debugConsole);
    /// <summary>Сообщает действующие внутренние правила кэша после определения JSON, окружения и командной строки.</summary>
    [LoggerMessage(2102, LogLevel.Information, "Full-page cache configuration: enabled {Enabled}, budget {CacheBytes}, entries {CacheEntries}")]
    public static partial void CachePolicy(ILogger logger, bool enabled, long cacheBytes, int cacheEntries);
    /// <summary>Сообщает только проверенный код результата разбора без настроенной кодировки, пути, текста окружения и подробностей исключения.</summary>
    [LoggerMessage(2202, LogLevel.Warning, "Annotation configuration rejected: {IssueCode}; source encoding remains unknown unless explicitly overridden")]
    public static partial void AnnotationConfigurationIssue(ILogger logger, string issueCode);

    /// <summary>Необязательные фактические пиковые счётчики после выхода собственного процесса изображений; нули при MetricsAvailable=false не являются измеренными пиками.</summary>
    [LoggerMessage(2203, LogLevel.Debug, "Editing worker resources: {Mode}; counters available {MetricsAvailable}; peak working set {PeakWorkingSetBytes}; peak commit {PeakCommittedBytes}; CPU {CpuMs} ms")]
    internal static partial void EditingWorkerResources(ILogger logger, string mode, bool metricsAvailable,
        long peakWorkingSetBytes, long peakCommittedBytes, long cpuMs);
}
