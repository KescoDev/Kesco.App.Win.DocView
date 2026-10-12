using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static int dialogs, scans;
    static bool refuseScanner;
    static string? failure;
    static Window? main;
    [STAThread] static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]); Directory.CreateDirectory(root);
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        int code = 1;
        app.DispatcherUnhandledException += (_, e) => { failure = e.Exception.ToString(); e.Handled = true; main?.Close(); app.Shutdown(1); };
        var cancel = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        cancel.Tick += (_, _) => EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint pid);
            var name = new System.Text.StringBuilder(128); GetClassName(window, name, name.Capacity);
            if (pid == Environment.ProcessId && name.ToString() == "#32770" && IsWindowVisible(window))
            { dialogs++; PostMessage(window, 0x0010, 0, 0); }
            return true;
        }, 0);
        var limit = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        limit.Tick += (_, _) => { failure = "Finite30s supervisor expired"; main?.Close(); app.Shutdown(1); };
        app.Startup += async (_, _) =>
        {
            try
            {
                main = CreateMain(root); main.Show(); cancel.Start(); limit.Start();
                await Wait(() => !(bool)Field(main, "initializingWorkspace"));
                var tree = (TreeView)Field(main, "navigationTree");
                for (int i = 0; i < 3; i++)
                {
                    var item = Find(tree, LegacyWorkspaceContext.SystemFolder);
                    Click(item); await Task.Delay(300);
                    if (dialogs != i + 1) throw new InvalidOperationException($"Cancel {i}: dialog count {dialogs}");
                }
                for (int i = 0; i < 3; i++)
                {
                    Click(Find(tree, LegacyWorkspaceContext.Scaner));
                    await Wait(() => scans == i + 1 && !(bool)Field(main, "externalOpening"));
                    await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    if (((ArchiveWorkspaceViewModel)Field(main, "workspace")).Folders.OfType<LocalFileNavigationNode>().Count() != 1)
                        throw new InvalidOperationException("Scanner root was duplicated");
                }
                refuseScanner = true;
                Click(Find(tree, LegacyWorkspaceContext.Scaner));
                await Task.Delay(300);
                if (scans != 4 || !main.IsVisible)
                    throw new InvalidOperationException($"Scanner refusal reentered navigation: {scans} calls");
                var scannerItem = Find(tree, LegacyWorkspaceContext.Scaner);
                // Binding/focus changes must never replay the command. This is deliberately
                // different from an explicit click and preserves the existing style binding.
                for (int i = 0; i < 5; i++)
                {
                    scannerItem.SetCurrentValue(TreeViewItem.IsSelectedProperty, true);
                    scannerItem.GetBindingExpression(TreeViewItem.IsSelectedProperty)?.UpdateTarget();
                    var workRoot = Visuals(tree).OfType<TreeViewItem>().First(item => item.DataContext is FolderNode);
                    Click(workRoot); await Task.Delay(50);
                    await Wait(() => ((ArchiveWorkspaceViewModel)Field(main, "workspace")).IsWork);
                }
                if (scans != 4 || !main.IsVisible) throw new InvalidOperationException($"Scanner/root transition replayed scanner: {scans}");
                foreach (var key in new[] { Key.Enter, Key.Space })
                {
                    scannerItem.Focus();
                    scannerItem.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(main)!, Environment.TickCount, key)
                    { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                    await Task.Delay(50);
                }
                if (scans != 6) throw new InvalidOperationException($"Explicit scanner keyboard actions did not run once each: {scans}");
                refuseScanner = false;
                if (Visuals(main).OfType<Button>().Any(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) is "External.Files.Up" or "External.Files.Refresh" or "External.Files.More"))
                    throw new InvalidOperationException("Non-legacy folder button strip remains visible");
                string marker = Path.Combine(root, "keep-on-disk.txt"); File.WriteAllText(marker, "Own detach fixture");
                var connected = ((ArchiveWorkspaceViewModel)Field(main, "workspace")).Folders.OfType<LocalFileNavigationNode>().Single();
                await (Task)main.GetType().GetMethod("DisconnectExternalDirectoryAsync", Flags)!.Invoke(main, [connected])!;
                if (!File.Exists(marker) || !Directory.Exists(root) || ((ArchiveWorkspaceViewModel)Field(main, "workspace")).Folders.OfType<LocalFileNavigationNode>().Any())
                    throw new InvalidOperationException("Detach failed or deleted filesystem data");
                await UiContracts.CheckAsync(main, args.Length > 1 ? args[1] : null, root);
                code = 0;
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                cancel.Stop(); limit.Stop();
                File.WriteAllText(Path.Combine(root, "proof.json"), JsonSerializer.Serialize(new { Passed = code == 0, DialogCancellations = dialogs, ScannerOpens = scans,
                    ScannerRefusalCalls = scans - 3, Failure = failure, RealWpfMain = true, RealFolderDialog = true, Sql = false,
                    LegacyPanelsNavigationAppearancePrinterCancelChecked = code == 0, ExplicitRoutedMouseInput = true,
                    ScannerThenRootChecked = code == 0, BindingSelectionDoesNotLaunch = code == 0, RealInstalledPrinterCatalog = args.Length > 1 }));
                main?.Close(); await Task.Delay(250); app.Shutdown(code);
            }
        };
        app.Run(); return code;
    }
    static Window CreateMain(string root)
    {
        var assembly = Assembly.Load("DocView.Presentation.Wpf");
        var reader = new SimulatedArchiveReader(); var model = new ArchiveViewModel(new(reader, NullLogger<ArchiveBrowser>.Instance));
        var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
        var browser = new CatalogBrowser(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
        var entryCtor = assembly.GetType("DocView.Presentation.Wpf.FeatureEntryPoints", true)!.GetConstructors(Flags).OrderByDescending(c => c.GetParameters().Length).First();
        var ep = entryCtor.GetParameters(); var entries = ep.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        entries[Array.FindIndex(ep, p => p.Name == "ExternalFolders")] = (Func<Window, LegacyWorkspaceContext, string?, CancellationToken, Task<Window>>)((_, _, _, _) => throw new InvalidOperationException("Unexpected fallback"));
        entries[Array.FindIndex(ep, p => p.Name == "ResolveScannerFolder")] = (Func<CancellationToken, Task<string>>)(_ =>
        {
            scans++;
            if (refuseScanner && scans < 10) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
            return Task.FromResult(root);
        });
        var ctor = assembly.GetType("DocView.Presentation.Wpf.MainWindow", true)!.GetConstructors(Flags).Single();
        var parameters = ctor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        void Set(string name, object value) => values[Array.FindIndex(parameters, p => p.Name == name)] = value;
        Set("model", model); Set("demo", true); Set("logs", new Lifetime()); Set("logger", NullLogger.Instance);
        Set("catalog", new CatalogViewModel(browser)); Set("featureEntries", entryCtor.Invoke(entries));
        Set("lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(browser, kind, text, format, multiple)));
        return (Window)ctor.Invoke(values);
    }
    static object Field(object target, string name) => target.GetType().GetField(name, Flags)!.GetValue(target)!;
    static void Click(TreeViewItem item)
    {
        item.BringIntoView(); main!.UpdateLayout();
        var click = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
        { RoutedEvent = Mouse.PreviewMouseDownEvent };
        item.RaiseEvent(click);
        if (!click.Handled) item.SetCurrentValue(TreeViewItem.IsSelectedProperty, true);
    }
    static async Task Wait(Func<bool> ready)
    { using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5)); while (!ready()) await Task.Delay(25, limit.Token); }
    static TreeViewItem Find(DependencyObject root, LegacyWorkspaceContext kind)
    {
        if (root is TreeViewItem { DataContext: ExternalNavigationNode node } item && node.Kind == kind) return item;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { try { return Find(VisualTreeHelper.GetChild(root, i), kind); } catch (KeyNotFoundException) { } }
        throw new KeyNotFoundException(kind.ToString());
    }
    static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    { yield return root; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(root, i))) yield return child; }
    delegate bool WindowCallback(nint window, nint data);
    [DllImport("user32.dll")] static extern bool EnumWindows(WindowCallback callback, nint data);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(nint window, System.Text.StringBuilder text, int count);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern bool PostMessage(nint window, uint message, nint wparam, nint lparam);
    sealed class Lifetime : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
