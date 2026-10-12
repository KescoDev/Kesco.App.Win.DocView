using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using DocView.Application;
using DocView.DataAccess;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int DbCursor(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "DocView owned DB cursor proof", Width = 450, Height = 250 };
        string? failure = null; var checks = new List<string>(); var sqlOutcomes = new List<string>();
        var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor")!;
        var adapter = (IDisposable)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.NonPublic, null, [app.Dispatcher], null)!;
        window.Loaded += async (_, _) =>
        {
            Cursor? original = Mouse.OverrideCursor; Mouse.OverrideCursor = Cursors.Cross;
            try
            {
                for (int order = 0; order < 2; order++)
                {
                    var first = await Task.Run(DatabaseActivity.EnterAsync);
                    var second = await Task.Run(DatabaseActivity.EnterAsync);
                    Require(Mouse.OverrideCursor == Cursors.Wait && DatabaseActivity.ActiveCount == 2, "parallel entry");
                    (order == 0 ? first : second).Dispose();
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Require(Mouse.OverrideCursor == Cursors.Wait && DatabaseActivity.ActiveCount == 1, "parallel remaining");
                    (order == 0 ? second : first).Dispose();
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Require(Mouse.OverrideCursor == Cursors.Cross && DatabaseActivity.ActiveCount == 0, "parallel restored");
                    checks.Add("parallel-order-" + order);
                }
                foreach (string outcome in new[] { "success", "error", "timeout", "cancel" })
                {
                    var scope = await DatabaseActivity.EnterAsync();
                    var child = new Window { Owner = window, Title = "Owned child DB operation", Width = 300, Height = 180 };
                    child.Show();
                    Require(Mouse.OverrideCursor == Cursors.Wait, "child wait");
                    using var cancellation = new CancellationTokenSource();
                    cancellation.Cancel();
                    Require(DatabaseActivity.ActiveCount == 1 && Mouse.OverrideCursor == Cursors.Wait, "cancel pending drain");
                    child.Close();
                    Require(DatabaseActivity.ActiveCount == 1 && Mouse.OverrideCursor == Cursors.Wait, "child close pending drain");
                    scope.Dispose();
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Require(Mouse.OverrideCursor == Cursors.Cross, "outcome restored");
                    checks.Add(outcome + "-controlled-scope");
                }
                var database = SqlStandConfiguration.CreateReadOnlyProbeExecutor(NullLogger<SqlDatabaseExecutor>.Instance);
                foreach (string outcome in new[] { "success", "error", "timeout", "cancel" })
                {
                    using var cancellation = new CancellationTokenSource();
                    string sql = outcome switch
                    {
                        "success" => "WAITFOR DELAY '00:00:01'; SELECT 1;",
                        "error" => "WAITFOR DELAY '00:00:01'; RAISERROR('Owned cursor read proof',16,1);",
                        _ => "WAITFOR DELAY '00:00:08'; SELECT 1;"
                    };
                    var pending = database.QueryAsync<int>("Incident48.Cursor.Read." + outcome, sql, null, cancellation.Token);
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Require(Mouse.OverrideCursor == Cursors.Wait && DatabaseActivity.ActiveCount > 0, "actual SQL entry");
                    if (outcome == "cancel") cancellation.Cancel();
                    string actual;
                    try { await pending; actual = "success"; }
                    catch (OperationCanceledException) { actual = "cancel"; }
                    catch (DatabaseFailureException error) { actual = error.Kind == DatabaseFailureKind.Timeout ? "timeout" : "error"; }
                    await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Require(actual == outcome && Mouse.OverrideCursor == Cursors.Cross && DatabaseActivity.ActiveCount == 0, "actual SQL outcome " + outcome);
                    sqlOutcomes.Add(actual);
                }
                var closing = await DatabaseActivity.EnterAsync(); window.Close();
                Require(DatabaseActivity.ActiveCount == 1, "owner close is not operation completion");
                closing.Dispose();
                await app.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                Require(Mouse.OverrideCursor == Cursors.Cross, "owner drain restored");
                checks.Add("owner-close-then-drain");
            }
            catch (Exception error) { failure = error.GetType().Name + ": " + error.Message; }
            finally
            {
                adapter.Dispose(); Mouse.OverrideCursor = original;
                File.WriteAllText(Path.Combine(root, "db-cursor.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure,
                    ActualWpfAdapter = true, ActualMainAndChildWindows = true, ControlledActivityScopes = true,
                    ActualSqlDispatch = sqlOutcomes.Count == 4, ActualReadOnlySqlOutcomes = sqlOutcomes,
                    ActualWriteDispatch = false, Checks = checks, RemainingActivity = DatabaseActivity.ActiveCount }));
                window.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(window); return failure is null ? 0 : 1;
        static void Require(bool condition, string check) { if (!condition) throw new InvalidOperationException(check); }
    }
}
