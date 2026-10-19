using Microsoft.Extensions.Logging;
using DocView.Application;

namespace DocView.Infrastructure;

/// <summary>Bounded pre-UI launch overrides, independent of WPF and database construction.</summary>
/// <remarks>Program parses once before opening sinks, then applies CLI after JSON/env. Existing demo/file
/// arguments are forwarded without interpreting their values. Malformed recognized options fail before UI
/// or database access; diagnostics expose only a fixed code, never raw command-line text.</remarks>
public sealed record StartupCommandLine
{
    /// <summary>Unconsumed arguments for existing stand workflows and future file-open dispatch.</summary>
    public IReadOnlyList<string> RemainingArguments { get; private init; } = [];
    /// <summary>Explicit cache override; null retains the internal JSON/environment policy.</summary>
    public bool? FullPageCacheEnabled { get; private init; }
    /// <summary>Explicit absolute local journal directory, never reported as diagnostic text.</summary>
    public string? LogDirectory { get; private init; }
    /// <summary>Explicit default file threshold; configured category overrides remain active.</summary>
    public LogLevel? LogLevel { get; private init; }
    /// <summary>Requests the optional Debug console; does not change the file threshold.</summary>
    public bool DebugConsole { get; private init; }
    /// <summary>Explicit private invocation identity, accepted only with an exact synthetic stand mode.</summary>
    public Guid? SyntheticInvocation { get; private init; }
    /// <summary>Typed private launch input; parser construction performs no IO or application action.</summary>
    public LegacyLaunchRequest? LaunchRequest { get; private init; }
    /// <summary>Parses space-separated or equals-form values, rejecting duplicate recognized options.</summary>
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
                // This existing stand option consumes a path; do not mistake its value for a new launch flag.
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
    /// <summary>Overrides only explicit CLI fields after the loaded file policy; keeps mail/privacy/category policy.</summary>
    public DocViewLoggingOptions Apply(DocViewLoggingOptions options)
    {
        var levels = new Dictionary<string, LogLevel>(options.Levels, StringComparer.OrdinalIgnoreCase);
        if (LogLevel is { } level) levels["Default"] = level;
        return options with { Levels = levels, Directory = LogDirectory ?? options.Directory, DebugConsole = DebugConsole };
    }
    /// <summary>Overrides the startup cache flag without adding UI state or changing cache evidence/size rules.</summary>
    public DocumentViewRuntimeOptions Apply(DocumentViewRuntimeOptions options)
        => FullPageCacheEnabled is { } enabled ? options with { FullPageCacheEnabled = enabled } : options;
}

/// <summary>Safe launch validation error used before logger creation; contains no raw argument/path.</summary>
public sealed class StartupOptionException(string issueCode) : ArgumentException(issueCode)
{
    /// <summary>Fixed diagnostic code suitable for stderr/logging without formatting the original command line.</summary>
    public string IssueCode { get; } = issueCode;
}
