using System.IO;
using DocView.DataAccess;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal static partial class Program
{
    // Bootstrap values are inherited by this observer only, never by business configuration.
    private const string ObserverNamespace = "DOCVIEW_PRIVATE_OBSERVER_NAMESPACE";
    private const string ObserverDirectory = "DOCVIEW_PRIVATE_OBSERVER_LOG_DIRECTORY";
    private const string ObserverDisplayLevel = "DOCVIEW_PRIVATE_OBSERVER_DISPLAY_LEVEL";
    private static int RunManagementObserver()
    {
        string? identity = Environment.GetEnvironmentVariable(ObserverNamespace);
        string? directory = Environment.GetEnvironmentVariable(ObserverDirectory);
        if (identity is not null && (!Guid.TryParseExact(identity, "N", out var id) || id == Guid.Empty)) return 2;
        directory ??= DocViewLoggingOptions.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json")).Directory;
        directory = Path.GetFullPath(directory);
        var observer = new ManagementConsoleEntryPoint(directory,
            new ManagementConnectionEditor(new CurrentUserManagementConnectionWriter()), identity,
            initialDisplayLevel: Environment.GetEnvironmentVariable(ObserverDisplayLevel));
        return observer.RunAsync().GetAwaiter().GetResult();
    }
    private static void StartManagementObserver(StartupCommandLine startup, ILogger logger)
    {
        try
        {
            var start = ManagementConsoleLaunch.CreateObserverStartInfo(Environment.ProcessPath
                ?? throw new InvalidOperationException("ManagementExecutableUnavailable"));
            if (startup.SyntheticInvocation is { } invocation) start.Environment[ObserverNamespace] = invocation.ToString("N");
            else start.Environment.Remove(ObserverNamespace);
            if (startup.LogDirectory is { } directory) start.Environment[ObserverDirectory] = directory;
            else start.Environment.Remove(ObserverDirectory);
            if (startup.LogLevel is { } displayLevel) start.Environment[ObserverDisplayLevel] = displayLevel.ToString();
            else start.Environment.Remove(ObserverDisplayLevel);
            using var handle = System.Diagnostics.Process.Start(start)
                ?? throw new InvalidOperationException("ManagementObserverStartFailed");
            logger.LogInformation(new EventId(3110, "ManagementObserverStarted"), "Management observer started: {ObserverPid}", handle.Id);
        }
        catch (Exception error)
        {
            logger.LogWarning(new EventId(3111, "ManagementObserverStartFailed"), error,
                "Management observer failed to start; resident continues");
        }
    }
}
