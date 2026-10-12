using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using DocView.Infrastructure;
using Microsoft.Extensions.Logging;

internal static class Program
{
    [STAThread] static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "Agent B50 owned wait cursor probe", Width = 480, Height = 240 };
        int code = 1;
        window.Loaded += async (_, _) =>
        {
            IDisposable? first = null, second = null, lease = null;
            Cursor? initial = Mouse.OverrideCursor; string? failure = null;
            bool premature = false, stuck = false;
            string? during = null, after = null;
            try
            {
                await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs"), Levels = new Dictionary<string, LogLevel> { ["Default"] = LogLevel.Information } });
                using var logs = DocViewLoggingComposition.CreateFactory(sink);
                var type = Assembly.Load("DocView.Presentation.Wpf").GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
                IDisposable New() => (IDisposable)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [app.Dispatcher], null)!;
                first = New(); type.GetMethod("AttachLogger", BindingFlags.Instance | BindingFlags.NonPublic)?.Invoke(first, [logs.CreateLogger("DocView.Presentation.Wpf.DatabaseWaitCursor")]);
                lease = await Task.Run(DatabaseActivity.EnterAsync); second = New();
                first.Dispose(); first = null;
                premature = Mouse.OverrideCursor != Cursors.Wait && DatabaseActivity.ActiveCount == 1;
                during = Mouse.OverrideCursor?.ToString() ?? "Null";
                using (await DatabaseActivity.EnterAsync()) { }
                lease.Dispose(); lease = null;
                await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                stuck = Mouse.OverrideCursor != initial && DatabaseActivity.ActiveCount == 0;
                after = Mouse.OverrideCursor?.ToString() ?? "Null";
                if (args.Length <= 1 || args[1] != "Baseline")
                {
                    var checks = new List<string>();
                    async Task Verify(string name, int count, bool waiting)
                    {
                        await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        if (DatabaseActivity.ActiveCount != count || (Mouse.OverrideCursor == Cursors.Wait) != waiting)
                            throw new InvalidOperationException(name);
                        checks.Add(name);
                    }
                    for (int order = 0; order < 2; order++)
                    {
                        var left = await Task.Run(DatabaseActivity.EnterAsync); var right = await Task.Run(DatabaseActivity.EnterAsync);
                        try
                        {
                            await Verify("ParallelBegin" + order, 2, true);
                            (order == 0 ? left : right).Dispose(); await Verify("OtherOwnerRetained" + order, 1, true);
                            (order == 0 ? right : left).Dispose(); await Verify("ParallelDrained" + order, 0, false);
                        }
                        finally { left.Dispose(); right.Dispose(); }
                    }
                    var page = await (Task<IDisposable>)type.GetMethod("EnterPageLoadingAsync", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [app.Dispatcher])!;
                    try
                    {
                        using (await Task.Run(DatabaseActivity.EnterAsync)) await Verify("PageAndDatabase", 1, true);
                        await Verify("PageStillLoading", 0, true);
                    }
                    finally { page.Dispose(); }
                    await Verify("PageDrained", 0, false);
                    lease = await Task.Run(DatabaseActivity.EnterAsync); second.Dispose(); second = null;
                    await Verify("AdapterClosePreservesPendingDatabase", 1, true);
                    lease.Dispose(); lease = null; await Verify("ClosedAdapterDatabaseDrained", 0, false);
                    File.WriteAllText(Path.Combine(root, "cursor-scope-matrix.json"), JsonSerializer.Serialize(new { Passed = true, Checks = checks, CursorWritesByHarness = 0 }));
                }
                code = args.Length > 1 && args[1] == "Baseline" ? (premature || stuck ? 0 : 1) : (!premature && !stuck ? 0 : 1);
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                lease?.Dispose(); first?.Dispose(); second?.Dispose();
                File.WriteAllText(Path.Combine(root, "cursor-duplicate-owner.json"), JsonSerializer.Serialize(new { Passed = code == 0, PrematureRelease = premature, StuckAfterCompletion = stuck, Initial = initial?.ToString() ?? "Null", During = during, After = after, Failure = failure, DatabaseActivity.ActiveCount, CursorWritesByHarness = 0 }, new JsonSerializerOptions { WriteIndented = true }));
                window.Close(); app.Shutdown(code);
            }
        };
        app.Run(window); return code;
    }
}
