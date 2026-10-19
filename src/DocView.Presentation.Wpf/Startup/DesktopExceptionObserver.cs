using System.Windows;
using System.Windows.Threading;
using System.Runtime.ExceptionServices;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

/// <summary>Конечное завершение при первой ошибке; повторы не закрывают рекурсивно уже аварийное приложение.</summary>
internal sealed class DesktopExceptionObserver : IDisposable
{
    private readonly System.Windows.Application application;
    private readonly Window main;
    private readonly ILogger logger;
    private readonly Action requestShutdown;
    private readonly Func<Task> drainLogs;
    private readonly Action<int> terminate;
    private readonly TimeSpan deadline;
    private readonly CancellationTokenSource lifetime = new();
    private readonly Guid incident = Guid.NewGuid();
    private readonly long started = Stopwatch.GetTimestamp();
    private int failures, disposed, closed;
    private readonly int dispatcherThread = Environment.CurrentManagedThreadId;
    private int capturedPausedOrigin;
    private string phase = "Running";
    private Task? fallback;
    internal int ExitCode { get; private set; }
    internal Exception? FirstException { get; private set; }
    internal Task FallbackCompletion => fallback ?? Task.CompletedTask;
    internal DesktopExceptionObserver(System.Windows.Application application, Window main, ILogger logger,
        Action? requestShutdown = null, Func<Task>? drainLogs = null, Action<int>? terminate = null, TimeSpan? deadline = null)
    {
        this.application = application; this.main = main; this.logger = logger;
        this.requestShutdown = requestShutdown ?? main.Close;
        this.drainLogs = drainLogs ?? (() => Task.CompletedTask);
        this.terminate = terminate ?? Environment.Exit;
        this.deadline = deadline ?? TimeSpan.FromSeconds(30);
        application.DispatcherUnhandledException += UiFailure;
        AppDomain.CurrentDomain.FirstChanceException += FirstChance;
        AppDomain.CurrentDomain.UnhandledException += ProcessFailure;
        TaskScheduler.UnobservedTaskException += TaskFailure;
        main.Closed += Closed;
    }
    private void FirstChance(object? sender, FirstChanceExceptionEventArgs args)
    {
        // Фиксируем исходного управляемого вызывающего до перехвата и разворачивания стека в HwndSubclass.
        // Подходит только этот поток интерфейса и именно это исключение среды; пользовательские данные не исследуем.
        if (Environment.CurrentManagedThreadId != dispatcherThread || Volatile.Read(ref disposed) != 0 ||
            args.Exception is not InvalidOperationException error ||
            error.TargetSite?.Name != "WndProcHook" ||
            error.TargetSite.DeclaringType?.FullName != "System.Windows.Threading.Dispatcher" ||
            Interlocked.CompareExchange(ref capturedPausedOrigin, 1, 0) != 0) return;
        try
        {
            LogErrorContext(error, 0, "FirstChancePaused");
            string origin = Environment.StackTrace;
            bool truncated = origin.Length > 65536;
            if (truncated) origin = origin[..65536];
            logger.LogCritical(new EventId(1015, "DispatcherPausedOrigin"),
                "Paused dispatcher origin {IncidentId}; UI thread {FailureThreadId}, HResult {FailureHResult}, stack length {OriginLength}, truncated {OriginTruncated}; DB {DatabaseActiveCount}, page scopes {ViewPageCount}; shutdown {DispatcherShutdownStarted}/{DispatcherShutdownFinished}",
                incident, dispatcherThread, error.HResult, origin.Length, truncated, DatabaseActivity.ActiveCount,
                DesktopPageLoadObservation.Count, application.Dispatcher.HasShutdownStarted, application.Dispatcher.HasShutdownFinished);
            // SafeLogState ограничивает каждую простую строку 1024 символами, в том числе в локальном JSONL.
            int chunks = (origin.Length + 1023) / 1024;
            for (int index = 0; index < chunks; index++)
                logger.LogError(new EventId(1016, "DispatcherPausedOriginDetail"),
                    "Paused dispatcher {IncidentId} origin chunk {ChunkIndex}/{ChunkCount}: {OriginDetail}", incident, index, chunks,
                    origin.Substring(index * 1024, Math.Min(1024, origin.Length - index * 1024)));
        }
        catch { /* Наблюдатель первого возникновения исключения не должен менять его обработку. */ }
    }
    private void UiFailure(object sender, DispatcherUnhandledExceptionEventArgs args)
    {
        // Handled передаёт владение окончательному завершению, никогда не возвращая его обычной работе.
        args.Handled = true; ReportUiFailure(args.Exception);
    }
    internal void ReportUiFailure(Exception error)
    {
        application.Dispatcher.VerifyAccess();
        int number = Interlocked.Increment(ref failures); ExitCode = 1;
        if (number == 1) { FirstException = error; phase = "Requested"; fallback = FallbackAsync(); }
        LogFailure(error, number);
        if (number != 1) return;
        _ = application.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            if (lifetime.IsCancellationRequested) return;
            phase = "Closing";
            try { logger.LogInformation(new EventId(1014, "FatalDesktopCloseRequested"), "One terminal close requested for {IncidentId}; repeats {FailureCount}", incident, Volatile.Read(ref failures)); } catch { }
            try
            {
                requestShutdown();
            }
            catch (Exception closeError) { phase = "CloseFailed"; LogFailure(closeError, Interlocked.Increment(ref failures)); }
        }));
    }
    private void LogFailure(Exception error, int number)
    {
        LogErrorContext(error, number, "UnhandledUiFailure");
        string chain;
        try { chain = error.ToString(); }
        catch { chain = error.GetType().FullName + ": Exception.ToString unavailable"; }
        bool truncated = chain.Length > 65536;
        if (truncated) chain = chain[..65536];
        try
        {
            logger.LogCritical(new EventId(1003, "UnhandledUiFailure"), error,
                "Terminal desktop failure {IncidentId}, first {FirstFailure}, repeat {FailureNumber}, phase {ShutdownPhase}; type {FailureType}, HResult {FailureHResult}; exception length {ExceptionLength}, truncated {ExceptionTruncated}; thread {FailureThreadId}, apartment {Apartment}, dispatcher access {DispatcherAccess}, shutdown {DispatcherShutdownStarted}/{DispatcherShutdownFinished}, window enabled {WindowEnabled}, resize {ResizeOperationId}/{ResizeGeneration}, DB {DatabaseActiveCount}, page loading {PageLoading}, view pages {ViewPageCount}, scopes {ViewPageScopeIds}, correlation {DesktopContext}",
                incident, number == 1, number, phase, error.GetType().FullName, error.HResult, chain.Length, truncated,
                Environment.CurrentManagedThreadId, Thread.CurrentThread.GetApartmentState().ToString(), application.Dispatcher.CheckAccess(),
                application.Dispatcher.HasShutdownStarted, application.Dispatcher.HasShutdownFinished, main.IsEnabled,
                ImageResizeGesture.Operation(main), ImageResizeGesture.Generation(main), DatabaseActivity.ActiveCount,
                (main as MainWindow)?.FatalPageLoading ?? false, DesktopPageLoadObservation.Count, DesktopPageLoadObservation.ScopeIds,
                (main as MainWindow)?.FatalContext ?? "Unavailable");
            // Соблюдаем общий предел простой строки; у более длинных фрагментов середина неявно теряется.
            int chunks = (chain.Length + 1023) / 1024;
            for (int index = 0; index < chunks; index++)
                logger.LogError(new EventId(1008, "DesktopExceptionDetail"), "Desktop {IncidentId} failure {FailureNumber}, exception chunk {ChunkIndex}/{ChunkCount}: {ExceptionDetail}",
                    incident, number, index, chunks, chain.Substring(index * 1024, Math.Min(1024, chain.Length - index * 1024)));
        }
        catch { /* Диагностика не может перезапускать окончательное завершение или подавлять его запасной путь. */ }
    }
    private void LogErrorContext(Exception error, int number, string stage)
    {
        // Снимаем состояние только при ошибке. Без перехватчиков, опроса очереди, обновления компоновки и смены активного окна.
        try
        {
            logger.LogError(new EventId(1017, "DispatcherFailureContext"),
                "Dispatcher error {IncidentId}, stage {FailureStage}, failure {FailureNumber}, phase {ShutdownPhase}, since observer {ObserverElapsedMs} ms; target {FailureTarget}, runtime {RuntimeVersion}, WPF {WpfVersion}; thread {FailureThreadId}/{NativeThreadId}, state {ThreadState}, synchronization {SynchronizationContextType}, shutdown {DispatcherShutdownStarted}/{DispatcherShutdownFinished}",
                incident, stage, number, phase, Stopwatch.GetElapsedTime(started).TotalMilliseconds,
                error.TargetSite?.DeclaringType?.FullName + "." + error.TargetSite?.Name,
                RuntimeInformation.FrameworkDescription, typeof(Dispatcher).Assembly.GetName().Version?.ToString(),
                Environment.CurrentManagedThreadId, GetCurrentThreadId(), Thread.CurrentThread.ThreadState.ToString(),
                SynchronizationContext.Current?.GetType().FullName ?? "None",
                application.Dispatcher.HasShutdownStarted, application.Dispatcher.HasShutdownFinished);
            logger.LogError(new EventId(1019, "DispatcherFailureWindowContext"),
                "Dispatcher error window {IncidentId}, stage {FailureStage}, failure {FailureNumber}; window {WindowType}, HWND {WindowHandle}, loaded {WindowLoaded}, visible {WindowVisible}, active {WindowActive}, enabled {WindowEnabled}, measure/arrange valid {MeasureValid}/{ArrangeValid}, size {WindowWidth}/{WindowHeight}, state {WindowState}; keyboard {KeyboardFocusType}, capture {MouseCaptureType}, resize deferred {ResizeDeferred}; correlation {DesktopContext}",
                incident, stage, number,
                main.GetType().FullName, new WindowInteropHelper(main).Handle.ToInt64(), main.IsLoaded, main.IsVisible,
                main.IsActive, main.IsEnabled, main.IsMeasureValid, main.IsArrangeValid, main.ActualWidth, main.ActualHeight,
                main.WindowState.ToString(), Keyboard.FocusedElement?.GetType().FullName ?? "None",
                Mouse.Captured?.GetType().FullName ?? "None", ImageResizeGesture.IsDeferred(main),
                (main as MainWindow)?.FatalContext ?? "Unavailable");
            // Отдельное событие не превышает общий предел 32 полей; каждое поле — скалярное.
            var memory = GC.GetGCMemoryInfo();
            logger.LogError(new EventId(1018, "DispatcherFailureWorkContext"),
                "Dispatcher error work {IncidentId}, stage {FailureStage}, failure {FailureNumber}; first fatal {FirstFatalType}, HResult {FailureHResult}; DB {DatabaseActiveCount}, main page loading {PageLoading}, view pages {ViewPageCount}, page scopes {ViewPageScopeIds}, resize {ResizeOperationId}/{ResizeGeneration}; managed bytes {ManagedBytes}, heap {HeapBytes}, memory load {MemoryLoadBytes}, high load threshold {HighMemoryLoadThresholdBytes}",
                incident, stage, number, FirstException?.GetType().FullName ?? "None", error.HResult,
                DatabaseActivity.ActiveCount, (main as MainWindow)?.FatalPageLoading ?? false,
                DesktopPageLoadObservation.Count, DesktopPageLoadObservation.ScopeIds,
                ImageResizeGesture.Operation(main), ImageResizeGesture.Generation(main), GC.GetTotalMemory(false),
                memory.HeapSizeBytes, memory.MemoryLoadBytes, memory.HighMemoryLoadThresholdBytes);
        }
        catch { /* Диагностика ошибки не может менять исходное исключение и владение окончательным завершением. */ }
    }
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    private async Task FallbackAsync()
    {
        try
        {
            await Task.Delay(deadline, lifetime.Token).ConfigureAwait(false); phase = "Fallback";
            try { logger.LogCritical(new EventId(1004, "FatalShutdownFallback"), "Terminal desktop {IncidentId} did not drain in {DeadlineMs} ms; own process exit requested; first {FirstFailureType}, failures {FailureCount}", incident, deadline.TotalMilliseconds, FirstException?.GetType().FullName, Volatile.Read(ref failures)); } catch { }
            try { await drainLogs().WaitAsync(TimeSpan.FromSeconds(5)).ConfigureAwait(false); } catch { }
            if (!lifetime.IsCancellationRequested) terminate(1);
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
    }
    private void Closed(object? sender, EventArgs args)
    {
        if (Interlocked.Exchange(ref closed, 1) != 0) return;
        phase = "WindowClosed";
        try { logger.LogInformation(new EventId(1007, "FatalDesktopClosed"), "Desktop {IncidentId} closed; fatal {Fatal}, failures {FailureCount}", incident, ExitCode != 0, Volatile.Read(ref failures)); } catch { }
        lifetime.Cancel();
    }
    private void ProcessFailure(object sender, UnhandledExceptionEventArgs args) =>
        logger.LogCritical(new EventId(1005, "UnhandledProcessFailure"), args.ExceptionObject as Exception, "Unhandled process failure; terminating={Terminating}", args.IsTerminating);
    private void TaskFailure(object? sender, UnobservedTaskExceptionEventArgs args)
    { logger.LogError(new EventId(1006, "UnobservedTaskFailure"), args.Exception, "An unobserved background task failed"); args.SetObserved(); }
    public void Dispose()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        lifetime.Cancel();
        application.DispatcherUnhandledException -= UiFailure;
        AppDomain.CurrentDomain.FirstChanceException -= FirstChance;
        AppDomain.CurrentDomain.UnhandledException -= ProcessFailure;
        TaskScheduler.UnobservedTaskException -= TaskFailure;
        main.Closed -= Closed;
        // Единственный запасной путь учитывает отмену; не блокируем этот диспетчер при очистке.
    }
}
