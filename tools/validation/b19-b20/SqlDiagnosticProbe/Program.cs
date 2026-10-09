using System.Text.Json;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using DocView.Application;
using DocView.Infrastructure;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length is not (2 or 3)) return 2;
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (!File.Exists(args[0])) { if (DateTime.UtcNow > deadline) return 3; Thread.Sleep(20); }
        if (args.Length == 3 && args[2] == "StartupSplash") return SplashRun(args[1]);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var checks = new List<string>(); bool success = false; string failure = ""; uint dpi = 0;
        var owner = new Window { Title = "DocView synthetic SQL notification probe", Width = 640, Height = 300,
            Content = new TextBlock { Text = "Synthetic diagnostics: no database connections or writes.", Margin = new Thickness(20) } };
        AutomationProperties.SetAutomationId(owner, "SqlProbe.Owner");
        var options = new DocViewLoggingOptions { Directory = Path.Combine(args[1], "logs") };
        var logs = new JsonFileLoggerProvider(options); using var factory = DocViewLoggingComposition.CreateFactory(logs);
        var clock = new Clock(); using var session = SqlDiagnosticLogging.CreateSession(factory.CreateLogger("SqlProbe"), options, clock);
        using var presenter = new SqlErrorNotificationPresenter(owner, session);
        int admitted = 0; session.Notification += _ => admitted++;
        owner.Loaded += async (_, _) =>
        {
            try
            {
                dpi = GetDpiForWindow(new WindowInteropHelper(owner).Handle);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                var token = timeout.Token;
                var value = new SqlDiagnostic("DS_doc", SqlDiagnosticKind.Connection, "OpenDocuments", "Text", 53, 1, 16,
                    "Microsoft.Data.SqlClient.SqlException", -1, "Synthetic connection failure; password=synthetic-secret");
                await Task.Run(() => session.Publish(value), token);
                await Wait(() => owner.OwnedWindows.Cast<Window>().Any(), token);
                var panel = owner.OwnedWindows.Cast<Window>().Single();
                Assert(panel.IsVisible && panel.Title.Contains("подключиться"), "connection_visible");
                var root = AutomationElement.FromHandle(new WindowInteropHelper(panel).Handle);
                var close = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SqlErrors.Close"));
                var text = root.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "SqlErrors.Message"));
                Assert(text.Current.Name.Contains("DS_doc") && text.Current.Name.Contains("Synthetic connection") && !text.Current.Name.Contains("synthetic-secret"), "readable_reason_without_secret");
                await Task.Run(() => ((InvokePattern)close.GetCurrentPattern(InvokePattern.Pattern)).Invoke(), token);
                await Wait(() => owner.OwnedWindows.Count == 0, token);
                checks.Add("uia_close_owned_notification");
                clock.Seconds = 5; Assert(!session.Publish(value), "close_preserves_cooldown");
                await Task.Delay(100, token); Assert(owner.OwnedWindows.Count == 0, "no_replay_after_close");
                clock.Seconds = 30;
                await Task.WhenAll(Enumerable.Range(0,100).Select(_ => Task.Run(() => session.Publish(value), token)));
                await Wait(() => owner.OwnedWindows.Count == 1, token);
                Assert(admitted == 2, "background_duplicates_admitted_once");
                Assert(session.Publish(value with { Kind = SqlDiagnosticKind.Execution, Reason = "Synthetic missing table." }), "execution_admitted");
                await Wait(() => owner.OwnedWindows.Cast<Window>().Single().Title.Contains("выполнения"), token);
                checks.Add("execution_visible");
                Assert(session.Publish(value with { Kind = SqlDiagnosticKind.Timeout, Number = -2, Reason = "Synthetic timeout." }), "timeout_admitted");
                await Wait(() => owner.OwnedWindows.Cast<Window>().Single().Title.Contains("время ожидания"), token);
                checks.Add("timeout_visible");
                int heartbeat = 0; await owner.Dispatcher.InvokeAsync(() => heartbeat++);
                Assert(heartbeat == 1, "ui_dispatcher_responsive");
                session.Publish(value with { DatabaseKey = "DS_person" }); // queued on Dispatcher; dispose before yielding
                presenter.Dispose(); session.Dispose();
                await Task.Delay(100, token); Assert(owner.OwnedWindows.Count == 0, "shutdown_cancels_pending_delivery");
                await PreferenceWindows(owner, checks, token);
                await logs.DisposeAsync(); Assert(!logs.ShutdownTimedOut && logs.WriteFailureCount == 0, "owned_log_drain");
                success = true;
            }
            catch (Exception error) { failure = error.GetType().Name; }
            finally { presenter.Dispose(); session.Dispose(); await logs.DisposeAsync(); owner.Close(); app.Shutdown(); }
        };
        owner.Show(); app.Run();
        File.WriteAllText(Path.Combine(args[1],"result.json"),JsonSerializer.Serialize(new { Success=success, FailureType=failure, Checks=checks,
            DatabaseConnections=false, DatabaseWrites=false, NativeDpi=dpi, FullProductWiring=false }));
        return success ? 0 : 1;
        void Assert(bool condition,string code) { if (!condition) throw new InvalidOperationException(code); checks.Add(code); }
    }
    private static async Task Wait(Func<bool> condition,CancellationToken token)
    { while (!condition()) await Task.Delay(30,token); }
    private sealed class Clock : TimeProvider
    { internal int Seconds; public override long TimestampFrequency => 1; public override long GetTimestamp() => Seconds; }
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr hwnd);
}
