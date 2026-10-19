using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using DocView.Application;
using DocView.DataAccess;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

namespace DocView.Presentation.Wpf;

internal static partial class Program
{
    // StartAsync alone owns the common sink/factory through closed-window and cursor release diagnostics.
    private sealed class BorrowedDesktopLogs : IAsyncDisposable
    {
        internal static readonly BorrowedDesktopLogs Instance = new();
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private static int RunInteractive(StartupCommandLine startup, LegacyLaunchDispatcher? launches, Action<MainWindow> setLaunchOwner, bool showSplash,
        Action<ILoggerFactory> attachLogging, bool openConsole)
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        ExperimentalVisualTheme.Initialize();
        OwnedSearchActivation.Install();
        using var databaseWaitCursor = new DatabaseWaitCursor(application.Dispatcher);
        using var lifetime = new CancellationTokenSource();
        LegacyApplicationIcon.Install();
        application.SessionEnding += (_, _) => { lifetime.Cancel(); if (application.MainWindow is MainWindow main) main.RequestSystemExit(); };
        Task? run = null;
        application.Startup += (_, _) => run = StartAsync();
        int result = application.Run();
        // StartAsync владеет всеми ресурсами до Shutdown. Асинхронное продолжение в очереди
        // не должно пережить приложение или позднее освободить заимствованный журнал.
        if (run is { IsCompleted: false }) throw new InvalidOperationException("StartupOwnerNotDrained");
        run?.GetAwaiter().GetResult();
        return result;

        async Task StartAsync()
        {
            ILogger? lifetimeLogger = null;
            var pendingStages = new List<(string Stage, long Tick)>();
            JsonFileLoggerProvider? sink = null; ILoggerFactory? logging = null;
            SqlDiagnosticSession? sql = null; StartupSplashPresenter? splash = null;
            ManagementDiagnosticHost? management = null; DispatcherTimer? heartbeat = null;
            int exit = 1;
            try
            {
                bool standaloneSave = startup.RemainingArguments.Any(x => x is "--demo-save" or "--demo-save-unc" or "--demo-save-recovery");
                Observe("ConfigurationStarting");
                var options = await Task.Run(() => startup.Apply(DocViewLoggingOptions.Load(Path.Combine(AppContext.BaseDirectory, "appsettings.json"))), lifetime.Token);
                sink = await Task.Run(() => new JsonFileLoggerProvider(options), lifetime.Token);
                logging = DocViewLoggingComposition.CreateFactory(sink);
                databaseWaitCursor.AttachLogger(logging.CreateLogger<DatabaseWaitCursor>());
                attachLogging(logging);
                var logger = logging.CreateLogger("DocView.ApplicationLifetime");
                lifetimeLogger = logger;
                management = new(sink, logging.CreateLogger("DocView.Management"), startup.SyntheticInvocation?.ToString("N"));
                await management.StartAsync(lifetime.Token);
                heartbeat = new DispatcherTimer(TimeSpan.FromSeconds(1), DispatcherPriority.Background,
                    (_, _) => management.UiHeartbeat(), application.Dispatcher);
                management.UiHeartbeat();
                if (openConsole) StartManagementObserver(startup, logger);
                if (showSplash && !standaloneSave)
                {
                    splash = new(application.Dispatcher, observe: Observe);
                    // Закрытие при первой отрисовке отменяет инициализацию; штатное успешное
                    // завершение отсоединяет этот обработчик до закрытия собственного окна кабинета.
                    await splash.PresentAsync(lifetime.Token);
                    if (splash.Window is { } cabinet) cabinet.Closed += SplashCancelled;
                }

                foreach (var stage in pendingStages) LogStage(stage.Stage, stage.Tick);
                pendingStages.Clear(); Observe("ConfigurationLoaded");
                logger.LogInformation(new EventId(1000, "ApplicationStarting"), "DocView application starting; version {Version}", typeof(Program).Assembly.GetName().Version?.ToString());
                foreach (string issue in options.Issues) logger.LogWarning(new EventId(1001, "LoggingConfigurationFallback"), "Logging defaults retained: {IssueCode}", issue);
                RuntimeDiagnosticEvents.LoggingPolicy(logger, options.Levels["Default"].ToString(), options.RetentionDays,
                    options.FileSizeLimitBytes is not null, options.DebugConsole, sink.ConsoleAvailable);
                RuntimeDiagnosticEvents.DiagnosticEnabled(logger, sink.ConsoleAvailable);
                sql = SqlDiagnosticLogging.CreateSession(logging.CreateLogger("DocView.SqlDiagnostics"), options);
                exit = await RunAsync(startup, sink, logging, launches, setLaunchOwner, application, splash, sql, lifetime.Token, management);
            }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested || splash?.Completion == StartupSplashCompletion.Cancelled)
            { lifetime.Cancel(); exit = 0; }
            catch (Exception error)
            {
                logging?.CreateLogger("DocView.ApplicationLifetime").LogCritical(new EventId(1002, "StartupFailure"), error, "DocView startup failed");
                if (splash is not null) await splash.CompleteAsync(StartupSplashCompletion.FatalError);
                launches?.BeginShutdown();
                if (!lifetime.IsCancellationRequested)
                {
                    var issue = error is DatabaseConfigurationException configuration ? $"{configuration.Key}: {configuration.Code}" : "StartupFailure";
                    var text = new TextBlock { Text = "Не удалось запустить Архив документов.\n" + issue, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(16) };
                    AutomationProperties.SetAutomationId(text, "Startup.Error.Message");
                    var close = new Button { Content = "Закрыть", MinWidth = 100, Margin = new Thickness(16), IsCancel = true, IsDefault = true };
                    AutomationProperties.SetAutomationId(close, "Startup.Error.Close");
                    var layout = new StackPanel(); layout.Children.Add(text); layout.Children.Add(close);
                    var failure = new Window { Title = "Архив документов", Content = layout, Width = 420,
                        SizeToContent = SizeToContent.Height, WindowStartupLocation = WindowStartupLocation.CenterScreen };
                    AutomationProperties.SetAutomationId(failure, "Startup.Error.Window");
                    close.Click += (_, _) => failure.Close();
                    await ShowAndJoinAsync(application, failure, null);
                }
            }
            finally
            {
                if (splash is not null)
                {
                    if (splash.Window is { } cabinet) cabinet.Closed -= SplashCancelled;
                    await splash.CompleteAsync(lifetime.IsCancellationRequested ? StartupSplashCompletion.Cancelled : StartupSplashCompletion.Shutdown);
                    await splash.DisposeAsync();
                }
                if (launches is not null) { launches.BeginShutdown(); await launches.DisposeAsync(); }
                heartbeat?.Stop();
                if (management is not null) await management.DisposeAsync();
                sql?.Dispose();
                await application.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Background);
                databaseWaitCursor.AttachLogger(null);
                if (sink is not null) await sink.DisposeAsync();
                logging?.Dispose();
                // Ставим Shutdown в очередь после завершения этой задачи, сохраняя работающий
                // Dispatcher для каждой ожидаемой собственной очистки и окончательного продолжения.
                _ = application.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => application.Shutdown(exit)));
            }
            void SplashCancelled(object? sender, EventArgs args)
            {
                if (splash?.Completion == StartupSplashCompletion.Cancelled) lifetime.Cancel();
            }
            void Observe(string stage)
            {
                long tick = System.Diagnostics.Stopwatch.GetTimestamp();
                if (lifetimeLogger is null) { if (pendingStages.Count < 16) pendingStages.Add((stage,tick)); }
                else LogStage(stage,tick);
            }
            void LogStage(string stage, long tick) => lifetimeLogger?.LogInformation(new EventId(1003, "StartupStage"),
                "Startup stage {Stage}; monotonic {Timestamp}; frequency {TimestampFrequency}", stage, tick, System.Diagnostics.Stopwatch.Frequency);
        }
    }

    private static async Task ShowAndJoinAsync(System.Windows.Application application, Window main, StartupSplashPresenter? splash, CancellationToken startupToken = default)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? readiness = null;
        main.Closed += Closed;
        main.ContentRendered += Ready;
        application.MainWindow = main;
        // Закрытие заставки может совпасть с окончательным синхронным созданием окна. Сохраняем
        // владение окном и ожидаем его операции, даже когда запуск дошёл до ожидания Show.
        // Отмена передаётся его Dispatcher; ни окно, ни служба не остаются без владельца.
        using var cancellation = startupToken.Register(() =>
        {
            if (!application.Dispatcher.HasShutdownStarted)
                _ = application.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => { if (main is MainWindow owner) owner.RequestSystemExit(); else main.Close(); }));
        });
        try
        {
            main.Show();
            await closed.Task;
            if (readiness is not null) await readiness;
        }
        finally { main.Closed -= Closed; main.ContentRendered -= Ready; }
        void Closed(object? sender, EventArgs args) => closed.TrySetResult();
        void Ready(object? sender, EventArgs args)
        {
            main.ContentRendered -= Ready;
            readiness = splash?.CompleteAsync(startupToken.IsCancellationRequested ? StartupSplashCompletion.Cancelled : StartupSplashCompletion.MainReady) ?? Task.CompletedTask;
        }
    }

    private sealed class StartupLogger<T> : ILogger<T>
    {
        private ILogger<T> target = Microsoft.Extensions.Logging.Abstractions.NullLogger<T>.Instance;
        internal void Attach(ILogger<T> value) => Volatile.Write(ref target, value);
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => Volatile.Read(ref target).BeginScope(state);
        public bool IsEnabled(LogLevel level) => Volatile.Read(ref target).IsEnabled(level);
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error, Func<TState,Exception?,string> formatter)
            => Volatile.Read(ref target).Log(level,eventId,state,error,formatter);
    }
}
