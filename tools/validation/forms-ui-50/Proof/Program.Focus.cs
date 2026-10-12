using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static int Focus(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.OwnedSearchActivation")!;
        type.GetMethod("Install", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, null);
        var input = new TextBox { Text = "Owned focus", Margin = new Thickness(20) };
        var owner = new Window { Title = "DocView A50 owned focus proof", Content = input, Width = 620, Height = 500 };
        string? failure = null; var cases = new List<object>();
        owner.Loaded += async (_, _) =>
        {
            try
            {
                owner.Activate(); input.Focus();
                foreach (string route in new[] { "OK", "Cancel", "Escape-equivalent", "Nested" })
                {
                    var child = new Window { Owner = owner, Title = route, Width = 320, Height = 180, Content = new TextBox { Text = route } };
                    child.Show(); child.Activate();
                    await child.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (route == "Nested")
                    {
                        var nested = new Window { Owner = child, Title = "nested", Width = 200, Height = 120 };
                        nested.Show(); nested.Activate();
                        await nested.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var nestedHandle = new WindowInteropHelper(nested).Handle;
                        var before = GetForegroundWindow(); nested.Close();
                        await child.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        var after = GetForegroundWindow();
                        if (before != nestedHandle || after != new WindowInteropHelper(child).Handle)
                            throw new InvalidOperationException("NestedForegroundNotVerified");
                    }
                    var childHandle = new WindowInteropHelper(child).Handle;
                    var current = GetForegroundWindow();
                    if (current == IntPtr.Zero || current != childHandle) throw new InvalidOperationException("InteractiveChildForegroundUnavailable");
                    child.Close();
                    await owner.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    var foreground = GetForegroundWindow();
                    if (foreground != new WindowInteropHelper(owner).Handle) throw new InvalidOperationException("OwnerForegroundNotRestored");
                    cases.Add(new { Route = route, Before = current.ToInt64(), After = foreground.ToInt64(), ActivationAfterCloseByHarness = false });
                }
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "focus.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure,
                    Cases = cases, ActualCommonAdapter = true, ActualProductionRoutes = false, IntentionalAltTab = "NOT_RUN", ForegroundNotForcedAfterClose = true }));
                owner.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(owner); return failure is null ? 0 : 1;
    }
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
