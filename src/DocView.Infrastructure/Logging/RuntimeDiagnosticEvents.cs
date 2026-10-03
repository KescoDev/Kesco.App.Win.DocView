using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Typed, fixed-template startup contracts; caller passes policy facts, never config/CLI text.</summary>
/// <remarks>Used only by Program's composition. Generated methods retain standard ILogger/EventId semantics
/// and are covered by the common classification/redaction pipeline. Business events follow the same approach
/// in their owning Application module, without referencing Infrastructure.</remarks>
public static partial class RuntimeDiagnosticEvents
{
    /// <summary>Records non-sensitive effective logging policy without the directory or source configuration.</summary>
    [LoggerMessage(1007, LogLevel.Information, "Logging startup policy: default level {MinimumLevel}, retention days {RetentionDays}, size rolling {SizeRolling}, debug console {DebugConsole}, console available {ConsoleAvailable}")]
    public static partial void LoggingPolicy(ILogger logger, string minimumLevel, int retentionDays, bool sizeRolling, bool debugConsole, bool consoleAvailable);
    /// <summary>Confirms diagnostic collection; enabling it never widens the privacy policy.</summary>
    [LoggerMessage(1008, LogLevel.Debug, "Diagnostic logging active; console enabled {DebugConsole}")]
    public static partial void DiagnosticEnabled(ILogger logger, bool debugConsole);
    /// <summary>Reports the effective internal cache policy after JSON/environment/CLI resolution.</summary>
    [LoggerMessage(2102, LogLevel.Information, "Full-page cache configuration: enabled {Enabled}, budget {CacheBytes}, entries {CacheEntries}")]
    public static partial void CachePolicy(ILogger logger, bool enabled, long cacheBytes, int cacheEntries);
    /// <summary>Reports only a reviewed parser outcome code; no configured codepage, path, environment text or exception details.</summary>
    [LoggerMessage(2202, LogLevel.Warning, "Annotation configuration rejected: {IssueCode}; source encoding remains unknown unless explicitly overridden")]
    public static partial void AnnotationConfigurationIssue(ILogger logger, string issueCode);
}
