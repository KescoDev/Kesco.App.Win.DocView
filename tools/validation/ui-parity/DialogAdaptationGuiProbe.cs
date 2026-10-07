using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

/// <summary>Finite native B-UI-05 fixture for the twelve changed layouts, reusing the detached probe's public-port fixtures.</summary>
/// <remarks>The existing stand guard and independent supervisor own admission and deadlines. This host
/// shows real Views, records native HWND geometry and keyboard focus, and closes without invoking mutation
/// commands. Long text is injected only into presentation. Higher raster scales are never native DPI evidence.</remarks>
internal static class DialogAdaptationGuiProbe
{
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out NativeRect rect);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(IntPtr window);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public uint Flags; }
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    private const BindingFlags FixtureMembers = BindingFlags.Static | BindingFlags.NonPublic;
    private static readonly Type Fixture = typeof(DialogAdaptationLayoutProbe);
    private static readonly List<object> captures = [];
    private static Window owner = null!;
    private static string directory = "", current = "startup";

    [STAThread]
    private static int Main(string[] args)
    {
        directory = args[0];
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        owner = new Window { Title = "B-UI-05 HOST_SYNTHETIC owner", Width = 500, Height = 100, Left = 80, Top = 650 };
        AutomationProperties.SetAutomationId(owner, "BUI05.Owner");
        owner.Show();
        _ = app.Dispatcher.InvokeAsync(async () => app.Shutdown(await RunAsync(args[1] == "after")));
        return app.Run();
    }

    private static async Task<int> RunAsync(bool final)
    {
        try
        {
            var scenarios = ((IEnumerable)Fixture.GetMethod("Scenarios", FixtureMembers)!.Invoke(null, null)!).Cast<object>().ToArray();
            Json("phase-plan.json", scenarios.Select(x => Property<string>(x, "Name")).ToArray());
            foreach (var scenario in scenarios)
            {
                current = Property<string>(scenario, "Name");
                Window window;
                // The detached fixture preloads its grant queue without a UI context. A real
                // window must start that consumer on its owner dispatcher before subscribing.
                // Recreate through public ports, rather than changing private controller state.
                if (Property<string>(scenario, "View") == "SharedFolderAccessWindow")
                {
                    var grants = (ISharedGrantStore)Activator.CreateInstance(Fixture.GetNestedType("Grants", BindingFlags.NonPublic)!, true)!;
                    var model = new SharedFolderCommandsViewModel(new SharedFolderService(new SimulatedSharedFolderStore(new SimulatedArchiveReader()), grants, NullLogger<SharedFolderService>.Instance), new WorkFolderKey(1, 11));
                    Own(model);
                    string caption = (string)Fixture.GetField("LongCaption", FixtureMembers)!.GetValue(null)!;
                    var browser = (CatalogBrowser)Fixture.GetMethod("Browser", FixtureMembers)!.Invoke(null, null)!;
                    window = (Window)Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll")).GetType("DocView.Presentation.Wpf.SharedFolderAccessWindow", true)!, BindingFlags.Instance | BindingFlags.NonPublic, null, [model, caption, (Func<string, LookupViewModel>)(text => new(browser, LookupKind.Employee, text))], null)!;
                }
                else if (Property<string>(scenario, "View") == "SourceSearchWindow")
                {
                    var adapter = new LegacySearchXmlAdapter();
                    var model = Own(new FoundSearchViewModel(new FoundSearchService(new SimulatedFoundSearchStore([]), NullLogger<FoundSearchService>.Instance), new SearchXmlAnalyzer(adapter), criteriaEditor: new SearchCriteriaXmlEditor(adapter)));
                    await model.LoadCriteriaAsync("<Options><Option name='Название' value='Тест'/></Options>");
                    Func<Window, SearchCriterionEditSession, Task<IReadOnlyDictionary<string, string>?>> edit = (_, _) => Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
                    Func<Window, FoundSearchViewModel, Task<bool>> save = (_, _) => Task.FromResult(false);
                    window = NativeView("SourceSearchWindow", model, model.CriteriaDocument!.Xml, edit, save, false, false);
                    window.GetType().GetMethod("Render", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, [typeof(bool)], null)!.Invoke(window, [true]);
                }
                else if (Property<string>(scenario, "View") == "FolderRuleApplyWindow")
                {
                    var archive = new SimulatedArchiveReader();
                    var service = new FolderRuleService(archive, archive, archive, NullLogger<FolderRuleService>.Instance);
                    string caption = (string)Fixture.GetField("LongCaption", FixtureMembers)!.GetValue(null)!;
                    var model = Own(new FolderRulesViewModel(new WorkFolderKey(1, 11), caption, service, new ArchiveBrowser(archive, NullLogger<ArchiveBrowser>.Instance)));
                    await service.SaveAsync(new WorkFolderKey(1, 11), new FolderRuleDefinition("Тестовое правило", MessageText: "Тест"), null, default);
                    await model.LoadAsync(); await model.BeginApplyAsync(model.Items[0]);
                    window = NativeView("FolderRuleApplyWindow", model);
                }
                else if (Property<string>(scenario, "View") == "TypeSelectionWindow")
                {
                    var browser = (CatalogBrowser)Fixture.GetMethod("Browser", FixtureMembers)!.Invoke(null, null)!;
                    var model = Own(new LookupViewModel(browser, LookupKind.DocumentType, "1", LookupValueFormat.Types));
                    model.Selected.Add(new LookupSelection(2, (string)Fixture.GetField("LongCaption", FixtureMembers)!.GetValue(null)!));
                    window = NativeView("TypeSelectionWindow", model);
                }
                else window = Property<Func<Window>>(scenario, "Create")();
                window.SizeToContent = SizeToContent.Manual;
                window.Owner = owner;
                window.Width = Math.Max(window.MinWidth, Property<double>(scenario, "Width") + 16);
                window.Height = Math.Max(window.MinHeight, Property<double>(scenario, "Height") + 39);
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.Left = 80; window.Top = 80;
                window.Show(); window.Activate();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                if (Property<string>(scenario, "View") == "SharedFolderAccessWindow")
                    await Until(() => Walk((FrameworkElement)window.Content).OfType<Button>().Single(x => AutomationProperties.GetAutomationId(x) == "SharedAccess.Refresh").IsEnabled);
                var root = (FrameworkElement)window.Content;
                string stress = (string)Fixture.GetField("Stress", FixtureMembers)!.GetValue(null)!;
                foreach (var text in Walk(root).OfType<TextBlock>().Where(x => AutomationProperties.GetAutomationId(x).EndsWith(".Status", StringComparison.Ordinal)))
                    text.SetCurrentValue(TextBlock.TextProperty, stress);
                if (Property<string>(scenario, "View") == "SourceSearchWindow")
                    Fixture.GetMethod("PopulateSummary", FixtureMembers)!.Invoke(null, [root]);
                window.UpdateLayout();
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                var enabled = Walk(root).OfType<Button>().First(x => x.IsEnabled && AutomationProperties.GetAutomationId(x).Length > 0);
                enabled.Focus();
                var handle = new WindowInteropHelper(window).Handle;
                if (handle == IntPtr.Zero || !GetClientRect(handle, out var client) || !GetWindowRect(handle, out var outer)) throw new InvalidOperationException();
                var message = Walk(root).OfType<TextBlock>().FirstOrDefault(x => x.IsVisible && x.ActualHeight > 0 && Equals(x.ToolTip is ToolTip tip ? tip.Content : x.ToolTip, x.Text) && x.Text.Length > 100);
                var hover = message?.PointToScreen(new Point(Math.Min(15, message.ActualWidth / 2), message.ActualHeight / 2));
                Json(current + ".prepare.json", new { WindowHandle = handle.ToInt64(), MenuId = "", PrepareId = "", PrepareKey = "TAB", TabIds = Array.Empty<string>(), Hover = final && hover is not null, HoverX = hover is null ? 0 : (int)(hover.Value.X - outer.Left), HoverY = hover is null ? 0 : (int)(hover.Value.Y - outer.Top) });
                File.WriteAllText(Path.Combine(directory, current + ".prepare"), "ready");
                await Until(() => File.Exists(Path.Combine(directory, current + ".prepared")));
                await Task.Delay(150);
                bool nativeFocus = window.IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject;
                if (!nativeFocus) throw new InvalidOperationException();
                if (final && hover is not null) await Until(() => NativeTooltips().Any());
                var popups = NativeTooltips().ToArray();
                var monitor = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(MonitorFromWindow(handle, 2), ref monitor)) throw new InvalidOperationException();
                var popupStates = popups.Select(x =>
                {
                    if (!GetWindowRect(x.Handle, out var bounds)) throw new InvalidOperationException();
                    bool fits = bounds.Left >= monitor.Work.Left && bounds.Top >= monitor.Work.Top && bounds.Right <= monitor.Work.Right && bounds.Bottom <= monitor.Work.Bottom;
                    if (!fits) throw new InvalidOperationException();
                    var captions = Walk(x.RootVisual).OfType<TextBlock>().Where(text => text.Text.Length > 100).ToArray();
                    bool wrapped = captions.Length > 0 && captions.All(text => text.TextWrapping == TextWrapping.Wrap && text.ActualHeight > 24);
                    if (final && !wrapped) throw new InvalidOperationException();
                    return new { WindowHandle = x.Handle.ToInt64(), Dpi = GetDpiForWindow(x.Handle), FitsNativeWorkArea = fits, FullCaptionWrapped = wrapped, FullCaptionLength = captions.Select(text => text.Text.Length).DefaultIfEmpty().Max(), bounds.Left, bounds.Top, Width = bounds.Right - bounds.Left, Height = bounds.Bottom - bounds.Top };
                }).ToArray();
                bool wrappedRowReachable = true;
                if (Property<string>(scenario, "View") == "SourceSearchWindow")
                {
                    var summary = Walk(root).OfType<ListBox>().Single(x => AutomationProperties.GetAutomationId(x) == "Found.Summary");
                    var viewer = Walk(summary).OfType<ScrollViewer>().Single();
                    var row = (FrameworkElement)summary.ItemContainerGenerator.ContainerFromIndex(0);
                    if (row.ActualHeight > viewer.ActualHeight)
                    {
                        viewer.ScrollToEnd();
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                        wrappedRowReachable = viewer.VerticalOffset > 0;
                        viewer.ScrollToHome();
                        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                    }
                }
                var commands = Walk(root).OfType<Button>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0).Select(x =>
                {
                    var bounds = x.TransformToAncestor(root).TransformBounds(new Rect(x.RenderSize));
                    return new { Id = AutomationProperties.GetAutomationId(x), Caption = x.Content?.ToString() ?? "", Enabled = x.IsEnabled, Default = x.IsDefault, Cancel = x.IsCancel, TabIndex = KeyboardNavigation.GetTabIndex(x), bounds.X, bounds.Y, bounds.Width, bounds.Height };
                }).ToArray();
                bool buttonsFit = commands.All(x => x.X >= -1 && x.Y >= -1 && x.Width >= 24 && x.Height >= 12 && x.X + x.Width <= root.ActualWidth + 1 && x.Y + x.Height <= root.ActualHeight + 1);
                bool listsFit = Walk(root).OfType<ListBox>().Where(x => AutomationProperties.GetAutomationId(x).Length > 0).All(x => x.ActualHeight >= 24 && x.ActualWidth >= 50 && VirtualizingPanel.GetIsVirtualizing(x));
                if (final && (!buttonsFit || !listsFit || !wrappedRowReachable)) throw new InvalidOperationException();
                var state = new { Phase = current, Kind = "HOST_SYNTHETIC_NATIVE_GUI", WindowHandle = handle.ToInt64(), Dpi = GetDpiForWindow(handle), ClientWidth = client.Right - client.Left, ClientHeight = client.Bottom - client.Top, Commands = commands, ButtonsFit = buttonsFit, ListsFit = listsFit, WrappedRowReachable = wrappedRowReachable, ScrollRoute = "programmatic ScrollToEnd on native View; keyboard scroll not claimed", NativeFocusAfterTab = nativeFocus, HoverTooltipObserved = popups.Length > 0, PopupHandles = popups.Select(x => x.Handle.ToInt64()).ToArray(), PopupStates = popupStates, DismissPopup = false, CloseId = "NATIVE_OWNER", NativeTabOrder = Array.Empty<string>() };
                captures.Add(state); Json(current + ".json", state);
                File.WriteAllText(Path.Combine(directory, current + ".ready"), "ready");
                await Until(() => File.Exists(Path.Combine(directory, current + ".release")));
                await Until(() => !window.IsVisible && !NativeTooltips().Any());
            }
            foreach (object resource in ((IEnumerable)Fixture.GetField("owned", FixtureMembers)!.GetValue(null)!).Cast<object>().Reverse())
            {
                if (resource is IAsyncDisposable asyncDisposable) await asyncDisposable.DisposeAsync();
                else if (resource is IDisposable disposable) disposable.Dispose();
            }
            int writes = (int)Fixture.GetField("mutations", FixtureMembers)!.GetValue(null)!;
            if (writes != 0) throw new InvalidOperationException();
            Json("probe-result.json", new { Success = true, Kind = "HOST_SYNTHETIC_NATIVE_GUI", Writes = writes, SqlUsed = false, Phases = captures });
            owner.Close();
            return 0;
        }
        catch (Exception error)
        {
            Json("probe-result.json", new { Success = false, Phase = current, FailureType = error.GetType().Name, SqlUsed = false });
            return 1;
        }
    }

    private static T Property<T>(object value, string name) => (T)value.GetType().GetProperty(name)!.GetValue(value)!;
    private static T Own<T>(T value) where T : class { ((IList)Fixture.GetField("owned", FixtureMembers)!.GetValue(null)!).Add(value); return value; }
    private static Window NativeView(string name, params object?[] arguments) => (Window)Activator.CreateInstance(Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "DocView.Presentation.Wpf.dll")).GetType("DocView.Presentation.Wpf." + name, true)!, BindingFlags.Instance | BindingFlags.NonPublic, null, arguments, null)!;
    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        if (root is UIElement { Visibility: not Visibility.Visible }) yield break;
        yield return root;
        for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) foreach (var child in Walk(VisualTreeHelper.GetChild(root, index))) yield return child;
    }
    private static IEnumerable<HwndSource> NativeTooltips() => PresentationSource.CurrentSources.OfType<HwndSource>().Where(x => !x.IsDisposed && x.RootVisual is UIElement { IsVisible: true } && Walk(x.RootVisual).OfType<ToolTip>().Any(x => x.IsOpen));
    private static async Task Until(Func<bool> predicate)
    {
        var timer = Stopwatch.StartNew();
        while (!predicate()) { if (timer.Elapsed.TotalSeconds > 25) throw new TimeoutException(); await Task.Delay(25); }
    }
    private static void Json(string path, object value) => File.WriteAllText(Path.Combine(directory, path), JsonSerializer.Serialize(value));
}
