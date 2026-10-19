using System.Diagnostics;

namespace DocView.Infrastructure;

/// <summary>Separates the public GUI-plus-console request from the private observer process.</summary>
public sealed record ManagementConsoleLaunch(bool OpenConsole, bool ObserverOnly, string[] ApplicationArguments)
{
    /// <summary>Internal process route. The public --console option must never enter this route.</summary>
    public const string ObserverArgument = "--management-console-observer";

    /// <summary>Removes only the public switch, preserving ordinary document/startup arguments.</summary>
    public static ManagementConsoleLaunch Parse(IReadOnlyList<string> arguments)
    {
        if (arguments.Count == 1 && arguments[0].Equals(ObserverArgument, StringComparison.OrdinalIgnoreCase))
            return new(false, true, []);
        var remaining = new List<string>();
        bool open = false;
        foreach (string argument in arguments)
        {
            if (argument.Equals(ObserverArgument, StringComparison.OrdinalIgnoreCase) ||
                argument.StartsWith(ObserverArgument + "=", StringComparison.OrdinalIgnoreCase))
                throw new StartupOptionException("ManagementObserverArgumentsInvalid");
            if (argument.Equals("--console", StringComparison.OrdinalIgnoreCase))
            {
                if (open) throw new StartupOptionException("LaunchOptionDuplicate");
                open = true;
            }
            else if (argument.StartsWith("--console=", StringComparison.OrdinalIgnoreCase))
                throw new StartupOptionException("ManagementConsoleOptionInvalid");
            else remaining.Add(argument);
        }
        return new(open, false, remaining.ToArray());
    }

    /// <summary>Starts a separate observer without forwarding document arguments or restarting services.
    /// Disposing the returned process handle does not terminate the observer or resident.</summary>
    public static Process StartObserver(string executablePath)
        => Process.Start(CreateObserverStartInfo(executablePath))
            ?? throw new InvalidOperationException("ManagementObserverStartFailed");

    /// <summary>Builds the standalone executable invocation without shell command concatenation.</summary>
    public static ProcessStartInfo CreateObserverStartInfo(string executablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);
        var start = new ProcessStartInfo(executablePath) { UseShellExecute = false, CreateNoWindow = false };
        start.ArgumentList.Add(ObserverArgument);
        return start;
    }
}
