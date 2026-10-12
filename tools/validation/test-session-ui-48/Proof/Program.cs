using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;

internal static partial class Program
{
    [STAThread] private static int Main(string[] args)
    {
        if (args is ["Client", var processId, var root]) return Client(int.Parse(processId), root);
        if (args.Length != 3) return 2;
        if (args[1] == "Main") return MainGui(args[0], int.Parse(args[2]));
        if (args[1] == "Sql") return SqlAsync(args[0]).GetAwaiter().GetResult();
        if (args[1] is "Browser" or "BrowserCookies") return Browser(args[0], args[1] == "BrowserCookies");
        if (args[1] == "Cookies") return Cookies(args[0]);
        if (args[1] == "Focus") return Focus(args[0]);
        if (args[1] == "Visuals") return Visuals(args[0]);
        if (args[1] == "DbCursor") return DbCursor(args[0]);
        if (args[1] is not ("Baseline" or "Fixed")) return 2;
        string directory = args[0]; bool baseline = args[1] == "Baseline"; int seconds = int.Parse(args[2]);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        DataGrid grid = new DataGrid();
        grid.AutoGenerateColumns = false; grid.IsReadOnly = true; grid.CanUserAddRows = false;
        grid.EnableRowVirtualization = true; grid.EnableColumnVirtualization = true;
        VirtualizingPanel.SetVirtualizationMode(grid, VirtualizationMode.Recycling);
        VirtualizingPanel.SetCacheLength(grid, new VirtualizationCacheLength(0));
        grid.Columns.Add(baseline ? new DataGridCheckBoxColumn { Header = "Прочитан", Binding = new Binding(nameof(ArchiveDocumentRow.IsRead)) { Mode = BindingMode.OneWay } } :
            (DataGridColumn)typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.ArchiveReadStateColumn")!
                .GetMethod("Create", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null)!);
        grid.Columns.Add(new DataGridTextColumn { Header = "Название", Binding = new Binding(nameof(ArchiveDocumentRow.Title)) });
        var style = new Style(typeof(DataGridRow));
        style.Setters.Add(new Setter(AutomationProperties.AutomationIdProperty, new Binding(nameof(ArchiveDocumentRow.AutomationId)))); grid.RowStyle = style;
        AutomationProperties.SetAutomationId(grid, "Archive.Documents");
        var window = new Window { Title = "DocView INCIDENT48 owned UIA regression", Width = 600, Height = 450, Content = grid };
        string? failure = null; int cycles = 0; bool rowPeerPresent = false; Process? client = null;
        window.Loaded += async (_, _) =>
        {
            var watch = Stopwatch.StartNew();
            try
            {
                var peer = UIElementAutomationPeer.CreatePeerForElement(grid)!;
                var start = new ProcessStartInfo(Environment.ProcessPath!, "Client " + Environment.ProcessId + " \"" + directory + "\"")
                { UseShellExecute = false, CreateNoWindow = true };
                client = Process.Start(start)!; _ = client.Handle;
                while (watch.Elapsed.TotalSeconds < seconds)
                {
                    var rows = Enumerable.Range(1, 160).Select(i => new ArchiveDocumentRow(i, "Документ " + i, "Тип", "", null,
                        "", (i + cycles) % 2 == 0, "", null, (cycles % 3 == 0 ? "Catalog" : cycles % 3 == 1 ? "Found" : "Document") + "." + i, null)).ToArray();
                    grid.ItemsSource = rows; grid.SelectedItem = rows[cycles % rows.Length]; grid.ScrollIntoView(grid.SelectedItem);
                    grid.UpdateLayout();
                    peer.InvalidatePeer(); var children = peer.GetChildren();
                    rowPeerPresent |= children?.Any(x => x is DataGridItemAutomationPeer) == true;
                    if (cycles % 7 == 0) { grid.ItemsSource = Array.Empty<ArchiveDocumentRow>(); grid.UpdateLayout(); }
                    if (cycles % 11 == 0) { GC.Collect(); GC.WaitForPendingFinalizers(); }
                    cycles++; await Task.Delay(45);
                }
                grid.ItemsSource = new[] { new ArchiveDocumentRow(1, "Живой документ", "Тип", "", null, "", true, "", null, "Document.1", null) };
                grid.SelectedIndex = 0; grid.Focus(); grid.UpdateLayout();
                if (!rowPeerPresent || grid.SelectedIndex != 0 || grid.Items.Count != 1) throw new InvalidOperationException("LiveGridContractFailed");
                File.WriteAllText(Path.Combine(directory, "client.stop"), "stop");
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15)); await client.WaitForExitAsync(deadline.Token);
                if (client.ExitCode != 0) throw new InvalidOperationException("AutomationClientFailed");
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (client is not null && !client.HasExited) { File.WriteAllText(Path.Combine(directory, "client.stop"), "stop"); await Task.WhenAny(client.WaitForExitAsync(), Task.Delay(15000)); }
                client?.Dispose();
                File.WriteAllText(Path.Combine(directory, "grid.json"), JsonSerializer.Serialize(new { Baseline = baseline,
                    LiveStandardRowPeers = rowPeerPresent, Cycles = cycles, ElapsedSeconds = watch.Elapsed.TotalSeconds, Failure = failure,
                    OriginalUserRaceReproduced = false, Success = failure is null }));
                window.Close(); app.Shutdown(failure is null ? 0 : 1);
            }
        };
        app.Run(window); return failure is null ? 0 : 1;
    }

    private static int Client(int pid, string root)
    {
        int scans = 0, rows = 0, toggles = 0; string? failure = null;
        AutomationPropertyChangedEventHandler listener = (_, e) => { if (e.Property == TogglePattern.ToggleStateProperty) Interlocked.Increment(ref toggles); };
        try
        {
            Automation.AddAutomationPropertyChangedEventHandler(AutomationElement.RootElement, TreeScope.Subtree, listener, TogglePattern.ToggleStateProperty);
            var timer = Stopwatch.StartNew();
            while (!File.Exists(Path.Combine(root, "client.stop")) && timer.Elapsed.TotalSeconds < 700)
            {
                var window = AutomationElement.RootElement.FindFirst(TreeScope.Children, new PropertyCondition(AutomationElement.ProcessIdProperty, pid));
                if (window is not null)
                {
                    try
                    {
                        var grid = window.FindFirst(TreeScope.Descendants, new PropertyCondition(AutomationElement.AutomationIdProperty, "Archive.Documents"));
                        if (grid is not null)
                        {
                            var children = grid.FindAll(TreeScope.Descendants, System.Windows.Automation.Condition.TrueCondition);
                            rows += children.Cast<AutomationElement>().Count(x => x.Current.ControlType == ControlType.DataItem);
                            scans++;
                        }
                    }
                    catch (ElementNotAvailableException) { } // A client can retain retired rows across a reset.
                }
                Thread.Sleep(30);
            }
            if (scans == 0 || rows == 0) throw new InvalidOperationException("NoAccessibleRowsObserved");
        }
        catch (Exception error) { failure = error.ToString(); }
        finally { Automation.RemoveAllEventHandlers(); File.WriteAllText(Path.Combine(root, "client.json"), JsonSerializer.Serialize(new { Scans = scans, Rows = rows, ToggleEvents = toggles, Failure = failure })); }
        return failure is null ? 0 : 1;
    }
}
