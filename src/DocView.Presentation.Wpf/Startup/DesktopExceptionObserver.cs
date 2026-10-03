using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Application-lifetime exception reporting through the common engine; never a watchdog or retry mechanism.</summary>
/// <remarks>Composition owns/unsubscribes this observer. UI failures request normal owned-window shutdown and a
/// nonzero exit, rather than continuing a failed action. MainWindow drains resources/logs before actual closure.
/// AppDomain termination can interrupt async collection: its record is best effort. Unobserved task reporting is
/// diagnostic fallback, not a substitute for task ownership. No raw exception/page/database text is logged.</remarks>
internal sealed class DesktopExceptionObserver:IDisposable
{
    private readonly System.Windows.Application application;
    private readonly Window main;
    private readonly ILogger logger;
    private bool disposed;
    /// <summary>Nonzero after fatal desktop failure; Program combines it with the normal message-loop result.</summary>
    internal int ExitCode{get;private set;}
    internal DesktopExceptionObserver(System.Windows.Application application,Window main,ILogger logger)
    {
        this.application=application;this.main=main;this.logger=logger;
        application.DispatcherUnhandledException+=UiFailure;
        AppDomain.CurrentDomain.UnhandledException+=ProcessFailure;
        TaskScheduler.UnobservedTaskException+=TaskFailure;
    }
    private void UiFailure(object sender,DispatcherUnhandledExceptionEventArgs args)
    {
        logger.LogCritical(new EventId(1003,"UnhandledUiFailure"),args.Exception,"Unhandled desktop operation failed; application shutdown requested");
        ExitCode=1;args.Handled=true;
        try{main.Close();}
        catch(Exception error)
        {logger.LogCritical(new EventId(1004,"FatalShutdownFailure"),error,"Owned desktop shutdown failed");application.Shutdown(1);}
    }
    private void ProcessFailure(object sender,UnhandledExceptionEventArgs args)
        =>logger.LogCritical(new EventId(1005,"UnhandledProcessFailure"),args.ExceptionObject as Exception,
            "Unhandled process failure; terminating={Terminating}",args.IsTerminating);
    private void TaskFailure(object? sender,UnobservedTaskExceptionEventArgs args)
    {
        logger.LogError(new EventId(1006,"UnobservedTaskFailure"),args.Exception,"An unobserved background task failed");args.SetObserved();
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;application.DispatcherUnhandledException-=UiFailure;
        AppDomain.CurrentDomain.UnhandledException-=ProcessFailure;TaskScheduler.UnobservedTaskException-=TaskFailure;
    }
}
