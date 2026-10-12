using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows.Automation;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    private static int MainGui(string root, int seconds)
    {
        // Launch the exact build whose managed assembly is referenced by this proof.
        string directory = Path.GetDirectoryName(typeof(ElectronicFormPrintWorker).Assembly.Location)!;
        var ancestor = new DirectoryInfo(AppContext.BaseDirectory);
        while (ancestor is not null && !File.Exists(Path.Combine(ancestor.FullName, "Directory.Build.props"))) ancestor = ancestor.Parent;
        string checkout = ancestor?.FullName ?? throw new InvalidOperationException("CheckoutRootMissing");
        string main = Path.Combine(checkout, "src/DocView.Presentation.Wpf/bin/tiff/Managed/Release/net10.0-windows/DocView.exe");
        var start = new ProcessStartInfo(main, "--demo --synthetic-invocation " + Guid.NewGuid().ToString("N") +
            " --full-page-cache false --demo-display-profile \"" + Path.Combine(root, "display.json") + "\" --log-directory \"" + Path.Combine(root, "logs") + "\"")
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = root };
        Process? process = null; AutomationElement? window = null; string? failure = null; int cycles = 0, selections = 0, readActions = 0, rowScans = 0;
        int toggles = 0; var watch = Stopwatch.StartNew();
        AutomationPropertyChangedEventHandler listener = (_, e) => { if (e.Property == TogglePattern.ToggleStateProperty) Interlocked.Increment(ref toggles); };
        try
        {
            if (!File.Exists(main)) throw new FileNotFoundException("ExactDeveloperMainMissing");
            process = Process.Start(start)!; _ = process.Handle;
            while (window is null && watch.Elapsed.TotalSeconds < 45)
            {
                if (process.HasExited) throw new InvalidOperationException("MainExitedBeforeUI");
                window = AutomationElement.RootElement.FindFirst(TreeScope.Children, new AndCondition(new PropertyCondition(AutomationElement.ProcessIdProperty, process.Id),
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "DocView.MainWindow")));
                Thread.Sleep(100);
            }
            if (window is null) throw new InvalidOperationException("NoOwnedMainWindow");
            Automation.AddAutomationPropertyChangedEventHandler(window, TreeScope.Subtree, listener, TogglePattern.ToggleStateProperty, AutomationElement.NameProperty);
            watch.Restart();
            while (watch.Elapsed.TotalSeconds < seconds)
            {
                if (process.HasExited) throw new InvalidOperationException("UnexpectedMainExit");
                try
                {
                    var tree = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "Archive.Folders"));
                    var folders = tree?.FindAll(TreeScope.Descendants, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TreeItem));
                    if (folders is { Count: > 0 } && cycles % 4 == 0)
                    {
                        var folder = folders[(cycles / 4) % folders.Count];
                        if (folder.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var choice)) { ((SelectionItemPattern)choice).Select(); selections++; }
                    }
                    var grid = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "Archive.Documents"));
                    var rows = grid?.FindAll(TreeScope.Children, new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.DataItem));
                    if (rows is { Count: > 0 })
                    {
                        rowScans += rows.Count;
                        var row = rows[cycles % rows.Count];
                        if (row.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var select)) { ((SelectionItemPattern)select).Select(); selections++; }
                        // Read-state command is permitted only in explicit demo, with private invocation state.
                        if (cycles % 3 == 0 && row.Current.AutomationId.StartsWith("Document.", StringComparison.Ordinal))
                        {
                            if (grid!.Current.IsEnabled && grid.Current.IsKeyboardFocusable) grid.SetFocus();
                            var handle = new IntPtr(window.Current.NativeWindowHandle);
                            if (GetForegroundWindow() == handle)
                            {
                                PostMessage(handle, 0x100, new IntPtr(0x20), IntPtr.Zero);
                                PostMessage(handle, 0x101, new IntPtr(0x20), IntPtr.Zero); readActions++;
                            }
                        }
                    }
                    if (cycles % 2 == 0) { int ignored = 0; Invoke("Archive.Refresh", ref ignored); }
                    cycles++;
                }
                catch (ElementNotAvailableException) { } // Expected client invalidation across page/folder replacement.
                Thread.Sleep(350);
            }
            if (selections == 0 || rowScans == 0 || readActions == 0) throw new InvalidOperationException("RequiredArchiveRoutesNotExercised");
            ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close();
            if (!process.WaitForExit(30000) || process.ExitCode != 0) throw new InvalidOperationException("MainNormalCloseFailed");
        }
        catch (Exception error) { failure = error.ToString(); }
        finally
        {
            Automation.RemoveAllEventHandlers();
            if (process is { HasExited: false } && window is not null)
            { try { ((WindowPattern)window.GetCurrentPattern(WindowPattern.Pattern)).Close(); process.WaitForExit(15000); } catch { } }
            File.WriteAllText(Path.Combine(root, "main.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Cycles = cycles,
                Selections = selections, ReadActions = readActions, RowScans = rowScans, ToggleEvents = toggles, ElapsedSeconds = watch.Elapsed.TotalSeconds,
                MainSha256 = File.Exists(main) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(main))) : null,
                ManagedSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(typeof(ElectronicFormPrintWorker).Assembly.Location))),
                ActualMainArchiveGui = true, ControlledDemo = true, NativeSql = false, ElectronicEndpoint = false, NormalExit = process?.HasExited == true && process.ExitCode == 0 }));
            process?.Dispose();
        }
        return failure is null ? 0 : 1;

        void Invoke(string id, ref int count)
        {
            var control = window!.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, id));
            if (control is not null && control.Current.IsEnabled && control.TryGetCurrentPattern(InvokePattern.Pattern, out var action))
            { ((InvokePattern)action).Invoke(); count++; }
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle, uint message, IntPtr wParam, IntPtr lParam);
}
