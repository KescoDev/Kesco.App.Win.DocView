using Microsoft.Extensions.Logging;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Ограниченные параметры запуска до интерфейса, независимые от WPF и создания БД.</summary>
/// <remarks>Program parses once before opening sinks, then applies CLI after JSON/env. Existing demo/file
/// arguments are forwarded without interpreting their values. Malformed recognized options fail before UI
/// or database access; diagnostics expose only a fixed code, never raw command-line text.</remarks>
public sealed record StartupCommandLine
{
    /// <summary>Необработанные аргументы существующих операций стенда и диспетчеризации открытия файлов.</summary>
    public IReadOnlyList<string> RemainingArguments { get; private init; } = [];
    /// <summary>Явная настройка кэша; null сохраняет внутренние правила JSON и окружения.</summary>
    public bool? FullPageCacheEnabled { get; private init; }
    /// <summary>Явный абсолютный локальный каталог журнала, не выдаваемый диагностическим текстом.</summary>
    public string? LogDirectory { get; private init; }
    /// <summary>Явный порог файла по умолчанию; настроенные исключения категорий остаются действующими.</summary>
    public LogLevel? LogLevel { get; private init; }
    /// <summary>Запрашивает необязательную консоль Debug без изменения порога файлового журнала.</summary>
    public bool DebugConsole { get; private init; }
    /// <summary>Явный закрытый идентификатор вызова, принимаемый только с точным искусственным режимом стенда.</summary>
    public Guid? SyntheticInvocation { get; private init; }
    /// <summary>Типизированный закрытый ввод запуска; создание разборщика не выполняет ввод-вывод и действия приложения.</summary>
    public LegacyLaunchRequest? LaunchRequest { get; private init; }
    /// <summary>Разбирает значения через пробел и знак равенства, отклоняя повторные распознанные параметры.</summary>
    /// <exception cref="StartupOptionException">A recognized option is malformed; IssueCode is safe to display.</exception>
    public static StartupCommandLine Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count > 128 || arguments.Any(x => x is null || x.Length > 4096)) throw new StartupOptionException("LaunchArgumentsLimit");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase); var remaining = new List<string>(); var result = new StartupCommandLine();
        for (int index = 0; index < arguments.Count; index++)
        {
            string argument = arguments[index]; int separator = argument.IndexOf('='); string name = separator < 0 ? argument : argument[..separator];
            if (name is not null && !name.Equals("--full-page-cache", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("--log-directory", StringComparison.OrdinalIgnoreCase) && !name.Equals("--log-level", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("--debug-console", StringComparison.OrdinalIgnoreCase) && !name.Equals("--synthetic-invocation", StringComparison.OrdinalIgnoreCase))
            {
                remaining.Add(argument);
                // Этот существующий параметр стенда принимает путь; не считаем его значение новым флагом запуска.
                if (name.Equals("--demo-display-profile", StringComparison.OrdinalIgnoreCase) && separator < 0 && index + 1 < arguments.Count)
                    remaining.Add(arguments[++index]);
                continue;
            }
            if (!seen.Add(name!)) throw new StartupOptionException("LaunchOptionDuplicate");
            if (name!.Equals("--debug-console", StringComparison.OrdinalIgnoreCase))
            {
                if (separator >= 0) throw new StartupOptionException("DebugConsoleOptionInvalid"); result = result with { DebugConsole = true }; continue;
            }
            string value;
            if (separator >= 0) value = argument[(separator + 1)..];
            else if (index + 1 < arguments.Count && !arguments[index + 1].StartsWith("--", StringComparison.Ordinal)) value = arguments[++index];
            else throw new StartupOptionException("LaunchOptionValueMissing");
            if (name.Equals("--synthetic-invocation", StringComparison.OrdinalIgnoreCase))
            {
                if (!Guid.TryParseExact(value, "N", out var invocation) || invocation == Guid.Empty)
                    throw new StartupOptionException("SyntheticInvocationInvalid");
                result = result with { SyntheticInvocation = invocation };
            }
            else if (name.Equals("--full-page-cache", StringComparison.OrdinalIgnoreCase))
            {
                if (!bool.TryParse(value, out bool enabled)) throw new StartupOptionException("FullPageCacheOptionInvalid");
                result = result with { FullPageCacheEnabled = enabled };
            }
            else if (name.Equals("--log-level", StringComparison.OrdinalIgnoreCase))
            {
                if (!DocViewLoggingOptions.TryLevel(value, out var level)) throw new StartupOptionException("LogLevelOptionInvalid");
                result = result with { LogLevel = level };
            }
            else
            {
                try { DocViewLoggingOptions.ValidateDirectory(value); result = result with { LogDirectory = Path.GetFullPath(value) }; }
                catch (ArgumentException) { throw new StartupOptionException("LogDirectoryOptionInvalid"); }
            }
        }
        if (result.SyntheticInvocation is not null && !remaining.Any(value => value is "--demo" or "--demo-save" or
            "--demo-save-unc" or "--demo-save-recovery" or "--demo-substitution" or "--demo-auto-read" or
            "--demo-notifications" or "--demo-content-missing")) throw new StartupOptionException("SyntheticModeRequired");
        LegacyLaunchRequest launch;
        try { launch = LegacyLaunchDecoder.DecodeArguments(remaining); }
        catch (LegacyLaunchException failure) { throw new StartupOptionException(failure.IssueCode); }
        return result with { RemainingArguments = Array.AsReadOnly(remaining.ToArray()), LaunchRequest = launch };
    }
    /// <summary>Применяет только явно заданные поля командной строки после загруженных правил файла; сохраняет правила почты, конфиденциальности и категорий.</summary>
    public DocViewLoggingOptions Apply(DocViewLoggingOptions options)
    {
        var levels = new Dictionary<string, LogLevel>(options.Levels, StringComparer.OrdinalIgnoreCase);
        if (LogLevel is { } level) levels["Default"] = level;
        return options with { Levels = levels, Directory = LogDirectory ?? options.Directory, DebugConsole = DebugConsole };
    }
    /// <summary>Меняет начальный признак кэша без состояния интерфейса и изменения правил подтверждения и размера кэша.</summary>
    public DocumentViewRuntimeOptions Apply(DocumentViewRuntimeOptions options)
        => FullPageCacheEnabled is { } enabled ? options with { FullPageCacheEnabled = enabled } : options;
}

/// <summary>Безопасная ошибка проверки запуска до создания журнала; не содержит исходные аргументы и путь.</summary>
public sealed class StartupOptionException(string issueCode) : ArgumentException(issueCode)
{
    /// <summary>Постоянный диагностический код для stderr и журналирования без форматирования исходной командной строки.</summary>
    public string IssueCode { get; } = issueCode;
}
