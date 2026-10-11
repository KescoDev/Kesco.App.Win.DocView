using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;

internal static class FrameworkCloseProof
{
    internal static int Run(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var host = new Window { Title = "DocView owned framework close negative controls", Width = 400, Height = 180 };
        var receipts = new List<object>(); string? failure = null;
        host.Loaded += async (_, _) =>
        {
            try
            {
                foreach (string mode in new[] { "Ordinary", "OpenContextMenu", "MouseCapture", "ReleasedContextMenu", "ReleasedMouseCapture" })
                {
                    var child = new Window { Owner = host, Title = mode, Width = 340, Height = 140 };
                    var button = new Button { Content = "Owned control" }; child.Content = button;
                    var menu = new ContextMenu(); menu.Items.Add(new MenuItem { Header = "Owned no-op command" }); button.ContextMenu = menu;
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    int entered = 0; child.Closing += (_, _) => entered++; child.Closed += (_, _) => closed.TrySetResult();
                    child.Show(); await Task.Delay(100);
                    if (mode.Contains("ContextMenu")) menu.IsOpen = true;
                    if (mode.Contains("MouseCapture")) Mouse.Capture(button);
                    await Task.Delay(100);
                    if (mode.StartsWith("Released"))
                    { menu.IsOpen = false; if (Mouse.Captured == button) Mouse.Capture(null); await Task.Delay(100); }
                    IntPtr handle = new WindowInteropHelper(child).Handle;
                    long start = Stopwatch.GetTimestamp();
                    await Task.Run(() => ((WindowPattern)AutomationElement.FromHandle(handle).GetCurrentPattern(WindowPattern.Pattern)).Close());
                    await Task.WhenAny(closed.Task, Task.Delay(1500));
                    bool survived = !closed.Task.IsCompleted;
                    bool expectedSurvival = mode is "OpenContextMenu" or "MouseCapture";
                    receipts.Add(new { Mode = mode, ClosingEntered = entered, Closed = closed.Task.IsCompleted,
                        NativeHandle = handle.ToInt64(), IsEnabled = survived && child.IsEnabled,
                        MenuOpen = menu.IsOpen, CaptureRetained = Mouse.Captured == button,
                        MonotonicStart = start, ElapsedMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds,
                        Requests = 1, ExpectedSurvival = expectedSurvival, ModeledOriginalFailure = survived && entered == 0 && child.IsEnabled });
                    menu.IsOpen = false; if (Mouse.Captured == button) Mouse.Capture(null);
                    if (survived) child.Close();
                    await closed.Task.WaitAsync(TimeSpan.FromSeconds(3));
                    if (survived != expectedSurvival) throw new InvalidOperationException("UnexpectedFrameworkCloseControl:" + mode);
                }
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                File.WriteAllText(Path.Combine(root, "framework-close-controls.json"), JsonSerializer.Serialize(new
                    { Success = failure is null, Failure = failure, ActualWpf = true, UiAutomationClose = true,
                        ProductBugClaimed = false, Receipts = receipts }));
                host.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(host); return failure is null ? 0 : 1;
    }
}
