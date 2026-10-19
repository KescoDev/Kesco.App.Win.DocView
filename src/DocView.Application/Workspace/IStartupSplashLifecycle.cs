namespace DocView.Application;

/// <summary>Terminal signal; readiness means actual visible interactive main content, never constructor/handle creation.</summary>
public enum StartupSplashCompletion
{
    /// <summary>Main content has painted and can accept actions or show its own empty/error/loading state.</summary>
    MainReady,
    /// <summary>Fatal startup failure before an interactive main window.</summary>
    FatalError,
    /// <summary>Startup was cancelled.</summary>
    Cancelled,
    /// <summary>Application/Dispatcher shutdown.</summary>
    Shutdown
}

/// <summary>Single run-owned interactive-main presenter. Forwarded/helper/headless launches never create it.</summary>
public interface IStartupSplashLifecycle : IAsyncDisposable
{
    /// <summary>Await real first paint before heavy configuration/SQL/helper initialization. Never sync-wait on UI.</summary>
    Task PresentAsync(CancellationToken token);
    /// <summary>Updates the bounded RU/EN/ET caption after authoritative locale is available.</summary>
    Task UpdateLanguageAsync(string? language);
    /// <summary>Closes/disposes immediately, idempotently; no artificial minimum interval or successful timeout fallback.</summary>
    Task CompleteAsync(StartupSplashCompletion completion);
}
