using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Expression = System.Linq.Expressions.Expression;
using DocView.Application;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Logging;

internal static class Program
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly Assembly Wpf = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly System.Collections.Concurrent.ConcurrentQueue<string> trace = new();
    private static Type Type(string name) => Wpf.GetType("DocView.Presentation.Wpf." + name)!;
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner)!;
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethods(Members).Single(method => method.Name == name && method.GetParameters().Length == args.Length).Invoke(owner, args);
    private static object Construct(Type type, Action<ParameterInfo[], object?[]> configure)
    {
        var constructor = type.GetConstructors(Members).OrderByDescending(value => value.GetParameters().Length).First();
        var parameters = constructor.GetParameters(); var values = parameters.Select(parameter => parameter.HasDefaultValue ? parameter.DefaultValue : null).ToArray();
        configure(parameters, values); return constructor.Invoke(values);
    }
    private static void Set(ParameterInfo[] parameters, object?[] values, string name, object? value)
        => values[Array.FindIndex(parameters, parameter => parameter.Name == name)] = value;
    private static async Task Wait(Func<bool> ready)
    { for (int n = 0; n < 1200; n++) { if (ready()) return; await Task.Delay(10); } throw new TimeoutException("Owned window benchmark deadline."); }

    [STAThread]
    private static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("DOCVIEW_A63_CLEAR_CHILD_DIAGNOSTICS") == "1") Environment.SetEnvironmentVariable("DOTNET_DiagnosticPorts", null);
        if (args.Length != 5) throw new ArgumentException("worker archive-root format pages output-json");
        string worker = Path.GetFullPath(args[0]), root = Path.GetFullPath(args[1]), format = args[2], output = args[4]; int pages = int.Parse(args[3]);
        var source = new Source(root, format, pages);
        var renderers = new List<ProcessPageRenderer>();
        var notices = new Notices();
        var registry = new DocumentSessionRegistry(source, source, () => { var renderer = new ProcessPageRenderer(worker, new Capture<ProcessPageRenderer>("worker"), mismatchOutbox: notices); renderers.Add(renderer); return renderer; },
            NullLogger<DocumentContentCatalog>.Instance, fullPageCacheOptions: new(Enabled: false));
        object? budget = typeof(ProcessPageRenderer).Assembly.GetType("DocView.Infrastructure.SourceSnapshotBudget")?
            .GetProperty("Shared", BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)?.GetValue(null);
        long? Counter(string name) => budget?.GetType().GetProperty(name)?.GetValue(budget) as long?;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int result = 1;
        var memory = new List<object>();
        void Sample(string stage) { if (Environment.GetEnvironmentVariable("DOCVIEW_A63_ORIGINAL_PACING") != "1") memory.Add(MemorySample.Capture(stage, renderers, Counter("ReservedBytes"))); }
        var uiChecks = new List<string>();
        var timings = new Dictionary<string, double>(); var hashes = new Dictionary<string, string>(); Window? main = null, child = null;
        DocumentWindowViewModel? separate = null; long managedBefore = GC.GetTotalAllocatedBytes(true);
        PreviewViewModel? inspected = null; string step = "startup";
        bool explicitPageSelectionRecoveredFrame = false;
        bool naturalOpen = Environment.GetEnvironmentVariable("DOCVIEW_A62_NATURAL_OPEN") == "1";
        if (Environment.GetEnvironmentVariable("DOCVIEW_A63_DISPATCHER_TRACE") == "1")
        {
            var dispatch = new Dictionary<System.Windows.Threading.DispatcherOperation, long>();
            app.Dispatcher.Hooks.OperationStarted += (_, e) => dispatch[e.Operation] = Stopwatch.GetTimestamp();
            app.Dispatcher.Hooks.OperationCompleted += (_, e) =>
            {
                if (!dispatch.Remove(e.Operation, out long started)) return;
                double elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                if (elapsed < 5) return;
                var callback = typeof(System.Windows.Threading.DispatcherOperation).GetField("_method", Members)?.GetValue(e.Operation) as Delegate;
                trace.Enqueue(Stopwatch.GetTimestamp()+" UI dispatcher operation " + e.Operation.Priority + " " + callback?.Method.DeclaringType?.FullName + "." + callback?.Method.Name + " elapsed-ms=" + elapsed);
            };
        }
        app.Startup += async (_, _) =>
        {
            try
            {
                int projection = 0;
                PreviewViewModel Preview() => new(registry, new Capture<PreviewViewModel>("view-" + ++projection));
                Window MakeChild(DocumentReadContext context, int id, Action<DatabaseNotification> _)
                {
                    separate = new(context, id, Preview(), (_, document, _) => Task.FromResult<DocumentDetails?>(new(document, "Fixture", "Type", "1", null, "", 0, 1, default, default)));
                    child = (Window)Construct(Type("DocumentWindow"), (parameters, values) =>
                    { Set(parameters, values, "controller", separate); Set(parameters, values, "logger", new Capture<ProgramLogger>("wpf")); });
                    return child;
                }
                var preview = Preview(); inspected = preview; var model = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance), preview);
                var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var browser = new CatalogBrowser(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
                main = (Window)Construct(Type("MainWindow"), (parameters, values) =>
                {
                    Set(parameters, values, "model", model); Set(parameters, values, "demo", true); Set(parameters, values, "logs", new Logs()); Set(parameters, values, "logger", new Capture<ProgramLogger>("wpf"));
                    Set(parameters, values, "catalog", new CatalogViewModel(browser));
                    Set(parameters, values, "lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, valueFormat, multiple) => new(browser, kind, text, valueFormat, multiple)));
                    var delegateType = parameters.Single(parameter => parameter.Name == "documentWindowFactory").ParameterType;
                    var invoke = delegateType.GetMethod("Invoke")!; var inputs = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
                    var callback = (Func<DocumentReadContext, int, Action<DatabaseNotification>, Window>)MakeChild;
                    Set(parameters, values, "documentWindowFactory", Expression.Lambda(delegateType,
                        Expression.Convert(Expression.Invoke(Expression.Constant(callback), inputs), invoke.ReturnType), inputs).Compile());
                });
                if (Environment.GetEnvironmentVariable("DOCVIEW_A63_NORMAL_GEOMETRY") == "1") main.WindowState = WindowState.Normal;
                main.Width = 1200; main.Height = 800; main.Show(); var grid = (DataGrid)Field(main, "documents");
                await Wait(() => grid.Items.Count > 0 && grid.IsEnabled);
                var watch = Stopwatch.StartNew();
                Sample("before-admission"); step = "initial-image";
                grid.SelectedItem = grid.Items.Cast<ArchiveDocumentRow>().Single(row => row.DocumentId == 1002);
                await Wait(() => preview.ContentDocumentId == 1002 && !preview.IsBusy && !preview.IsContentBusy && preview.Frame is not null);
                timings["initial-image"] = watch.Elapsed.TotalMilliseconds; Sample("after-admission");
                hashes["initial-image"] = Convert.ToHexString(SHA256.HashData(preview.Frame!.Pixels));
                main.Activate(); grid.Focus(); Keyboard.Focus(grid); await Task.Delay(100);
                step = "command-readiness";
                await Wait(() => !model.IsBusy && ((ArchiveShellViewModel)Field(main, "shell")).Commands["Menu.NewWindow"].CanExecute(null));
                watch.Restart(); step = "second-window";
                if (!(bool)Call(main, "TryExecuteDocumentListShortcut60", Key.W, ModifierKeys.Control)!) throw new Exception("CtrlW route refused.");
                await Wait(() => separate is not null && separate.CanOpenActions && !separate.Preview.IsBusy && !separate.Preview.IsContentBusy);
                explicitPageSelectionRecoveredFrame = separate!.Preview.Frame is null;
                if (!naturalOpen) await separate.Preview.GoToPageAsync("1");
                await Wait(() => separate.Preview.Frame is not null && !separate.Preview.IsBusy);
                timings["second-window"] = watch.Elapsed.TotalMilliseconds; Sample("two-windows");
                int reads = source.Reads;
                watch.Restart(); await preview.GoToPageAsync(pages.ToString()); timings["main-last-page"] = watch.Elapsed.TotalMilliseconds;
                hashes["main-last-page"] = Convert.ToHexString(SHA256.HashData(preview.Frame!.Pixels));
                string state = Environment.GetEnvironmentVariable("DOCVIEW_A63_WINDOW_STATE") ?? "original";
                if (state == "child-focus-number") { child!.Activate(); var numberControl = (ComboBox)Field(Field(child, "surface"), "number"); numberControl.Focus(); Keyboard.Focus(numberControl); }
                if (state == "child-layout") { child!.Activate(); child.UpdateLayout(); await Task.Delay(150); }
                if (state == "main-layout") { main.Activate(); main.UpdateLayout(); await Task.Delay(150); }
                trace.Enqueue(Stopwatch.GetTimestamp()+" UI window-state " + state + " main=" + main.ActualWidth + "x" + main.ActualHeight + "/" + main.WindowState + " mainActive=" + main.IsActive + " childActive=" + child!.IsActive + " child=" + child.ActualWidth + "x" + child.ActualHeight + " dpi=" + System.Windows.Media.VisualTreeHelper.GetDpi(child).DpiScaleX);
                var pauseBefore = GC.GetTotalPauseDuration();
                trace.Enqueue(Stopwatch.GetTimestamp()+" UI child-random-start"); watch.Restart(); await separate!.Preview.GoToPageAsync(Math.Max(1, pages / 2).ToString()); timings["child-random-page"] = watch.Elapsed.TotalMilliseconds; trace.Enqueue(Stopwatch.GetTimestamp()+" UI child-random-completed");
                trace.Enqueue(Stopwatch.GetTimestamp()+" UI child-random-GC-pause-ms " + (GC.GetTotalPauseDuration() - pauseBefore).TotalMilliseconds);
                hashes["child-random-page"] = Convert.ToHexString(SHA256.HashData(separate.Preview.Frame!.Pixels));
                watch.Restart(); await preview.GoToPageAsync("1"); timings["main-return"] = watch.Elapsed.TotalMilliseconds;
                if (Environment.GetEnvironmentVariable("DOCVIEW_A63_SELECTOR_PROBE") == "1")
                {
                    var selector = (ComboBox)Field(Field(child!, "surface"), "number");
                    var textBox = (TextBox)selector.Template.FindName("PART_EditableTextBox", selector);
                    string probeFocus = Environment.GetEnvironmentVariable("DOCVIEW_A63_PROBE_FOCUS") ?? "original";
                    if (probeFocus == "main") main.Activate();
                    if (probeFocus == "child") child!.Activate();
                    if (probeFocus == "text") { child!.Activate(); textBox.Focus(); Keyboard.Focus(textBox); }
                    for (int n = 0; n < 12; n++)
                    {
                        using var probeProcess = Process.GetCurrentProcess();
                        trace.Enqueue(Stopwatch.GetTimestamp()+" UI selection-environment peer=" + (System.Windows.Automation.Peers.UIElementAutomationPeer.FromElement(textBox) is not null) + " listener=" + System.Windows.Automation.Peers.AutomationPeer.ListenerExists(System.Windows.Automation.Peers.AutomationEvents.TextPatternOnTextSelectionChanged) + " active=" + child!.IsActive + " focused=" + textBox.IsKeyboardFocusWithin + " layout=" + textBox.IsMeasureValid + "/" + textBox.IsArrangeValid);
                        var cpuBefore = probeProcess.TotalProcessorTime;
                        textBox.Select(0, 0); long selectAt = Stopwatch.GetTimestamp(); textBox.SelectAll();
                        trace.Enqueue(Stopwatch.GetTimestamp()+" UI selection-cpu-ms=" + (probeProcess.TotalProcessorTime - cpuBefore).TotalMilliseconds);
                        trace.Enqueue(Stopwatch.GetTimestamp()+" UI isolated-select-all elapsed-ms=" + Stopwatch.GetElapsedTime(selectAt).TotalMilliseconds);
                    }
                }
                if (Environment.GetEnvironmentVariable("DOCVIEW_A63_REPEAT_NAV") == "1")
                {
                    for (int n = 0; n < 8; n++)
                    {
                        var target = n % 2 == 0 ? separate.Preview : preview;
                        int next = n % 4 < 2 ? pages : 1;
                        trace.Enqueue(Stopwatch.GetTimestamp()+" UI repeated-start " + n);
                        watch.Restart(); await target.GoToPageAsync(next.ToString()); timings["repeat-" + n] = watch.Elapsed.TotalMilliseconds;
                        trace.Enqueue(Stopwatch.GetTimestamp()+" UI repeated-completed " + n);
                        if (Environment.GetEnvironmentVariable("DOCVIEW_A63_SETTLE") == "1")
                        {
                            await app.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                            timings["settled-" + n] = watch.Elapsed.TotalMilliseconds;
                            if (Environment.GetEnvironmentVariable("DOCVIEW_A63_CHECK_PROJECTION") == "1")
                            {
                                var surface = n % 2 == 0 ? Field(child!, "surface") : Field(main, "contentSurface");
                                if (!ReferenceEquals(Field(surface, "displayed"), target.Frame) || ((Image)Field(surface, "page")).Source is null)
                                    throw new Exception("Queued UI projection did not publish the current frame.");
                                uiChecks.Add("projected repeat " + n);
                            }
                        }
                    }
                }
                if (Environment.GetEnvironmentVariable("DOCVIEW_A63_CHECK_SELECTOR") == "1")
                {
                    var surface = Field(child!, "surface");
                    var selector = (ComboBox)Field(surface, "number");
                    child!.Activate(); selector.Focus(); Keyboard.Focus(selector);
                    selector.SetCurrentValue(ComboBox.TextProperty, "321");
                    Call(surface, "Render");
                    if (selector.Text != "321" || separate.Preview.PageNumber != "321") throw new Exception("Uncommitted page input was overwritten.");
                    uiChecks.Add("typed draft survives render");
                    var enter = selector.InputBindings.OfType<KeyBinding>().Single(binding => binding.Key == Key.Enter);
                    if (!enter.Command.CanExecute(null)) throw new Exception("Enter is disabled for valid page input.");
                    enter.Command.Execute(null);
                    await Wait(() => !separate.Preview.IsBusy && separate.Preview.PageIndex == 320);
                    uiChecks.Add("Enter commits typed page");
                    selector.Focus(); Keyboard.Focus(selector); selector.IsDropDownOpen = true; selector.SelectedIndex = 16;
                    await Wait(() => !separate.Preview.IsBusy && separate.Preview.PageIndex == 16);
                    selector.IsDropDownOpen = false;
                    await app.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    if (selector.Text != "17" || !System.Windows.Data.BindingOperations.IsDataBound(selector, ComboBox.TextProperty)) throw new Exception("Dropdown text/binding was lost.");
                    uiChecks.Add("dropdown commits page and retains text binding");
                    Keyboard.ClearFocus();
                    var first = separate.Preview.GoToPageAsync("12"); var latest = separate.Preview.GoToPageAsync("13");
                    await Task.WhenAll(first, latest);
                    await app.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    if (separate.Preview.PageIndex != 12 || selector.SelectedIndex != 12 || selector.Text != "13") throw new Exception("Latest page did not reach selector.");
                    uiChecks.Add("rapid latest navigation projects current selection");
                    bool nestedPump = false;
                    System.ComponentModel.PropertyChangedEventHandler reenter = (_, change) =>
                    {
                        if (nestedPump || change.PropertyName != nameof(PreviewViewModel.PageNumber) || !(bool)Field(surface, "updating")) return;
                        nestedPump = true; Call(surface, "Render"); Call(surface, "Render");
                        if (Field(surface, "renderRefresh") is System.Windows.Threading.DispatcherOperation { Status: System.Windows.Threading.DispatcherOperationStatus.Pending })
                            throw new Exception("Render reentry queued a callback before the outer transaction completed.");
                        var nested = new System.Windows.Threading.DispatcherFrame();
                        app.Dispatcher.InvokeAsync(() => nested.Continue = false, System.Windows.Threading.DispatcherPriority.ContextIdle);
                        System.Windows.Threading.Dispatcher.PushFrame(nested);
                    };
                    separate.Preview.PropertyChanged += reenter;
                    try { await separate.Preview.GoToPageAsync("14"); }
                    finally { separate.Preview.PropertyChanged -= reenter; }
                    await app.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle);
                    if (!nestedPump || selector.SelectedIndex != 13 || !ReferenceEquals(Field(surface, "displayed"), separate.Preview.Frame)) throw new Exception("Nested pump did not reconcile the latest frame.");
                    uiChecks.Add("nested dispatcher pump coalesces and projects latest frame");
                }
                if (source.Reads != reads) throw new Exception("Navigation performed metadata reads.");
                result = 0;
            }
            catch (Exception error) { File.WriteAllText(output + ".failure.txt", error + "\n" + JsonSerializer.Serialize(new
                { Step = step, MainStatus = inspected?.Status, MainContent = inspected?.ContentStatus, ChildStatus = separate?.Status,
                    ChildPreview = separate?.Preview.Status, ChildContent = separate?.Preview.ContentStatus,
                    ChildFrame = separate?.Preview.Frame is not null, ChildBusy = separate?.Preview.IsBusy })); }
            finally
            {
                var watch = Stopwatch.StartNew();
                if (child is not null) try { await ((Task)Call(child, "CloseOwnedAsync")!).WaitAsync(TimeSpan.FromSeconds(8)); } catch { result = 1; }
                if (main is not null)
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); main.Closed += (_, _) => closed.TrySetResult(); Call(main, "RequestExit");
                    try { await closed.Task.WaitAsync(TimeSpan.FromSeconds(8)); } catch { result = 1; }
                }
                await registry.DisposeAsync(); timings["close"] = watch.Elapsed.TotalMilliseconds; Sample("after-close");
                File.WriteAllLines(output + ".trace.txt", trace);
                using var current = Process.GetCurrentProcess();
                File.WriteAllText(output, JsonSerializer.Serialize(new { Result = result, Format = format, Pages = pages, Timings = timings, UiChecks = uiChecks, PixelDigests = hashes, Memory = memory, TimestampFrequency = Stopwatch.Frequency,
                    SourceOpens = Counter("SourceOpenCount"), SourceReadBytes = Counter("SourceReadBytes"), PeakSourceBytes = Counter("PeakBytes"),
                    SourceBytesAfterClose = Counter("ReservedBytes"), ManagedAllocatedBytes = GC.GetTotalAllocatedBytes(true) - managedBefore,
                    ParentPrivateBytesAfterClose = current.PrivateMemorySize64, RealSql = false, FullPageCache = false,
                    ExplicitPageSelectionRecoveredFrame = explicitPageSelectionRecoveredFrame,
                    NaturalOpen = naturalOpen,
                    ActualWindows = new { MainWidth = main?.ActualWidth, MainHeight = main?.ActualHeight, MainState = main?.WindowState.ToString(), ChildWidth = child?.ActualWidth, ChildHeight = child?.ActualHeight },
                    NormalGeometry = Environment.GetEnvironmentVariable("DOCVIEW_A63_NORMAL_GEOMETRY") == "1",
                    RepeatNavigation = Environment.GetEnvironmentVariable("DOCVIEW_A63_REPEAT_NAV") == "1",
                    DispatcherSettle = Environment.GetEnvironmentVariable("DOCVIEW_A63_SETTLE") == "1",
                    OriginalPacing = Environment.GetEnvironmentVariable("DOCVIEW_A63_ORIGINAL_PACING") == "1",
                    SubscriberTrace = Environment.GetEnvironmentVariable("DOCVIEW_A63_SUBSCRIBER_TRACE") == "1",
                    MetadataMismatchNotices = notices.Count,
                    Scope = "Actual main + CtrlW; explicit page1 unless NaturalOpen; UI-thread frame ready, not paint latency; actual window dimensions recorded; normal geometry only when requested; initial image excludes shell creation; OS cache uncontrolled" }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private sealed class ProgramLogger { }
    private sealed class Logs : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class Capture<T>(string role) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level != LogLevel.Trace || Environment.GetEnvironmentVariable("DOCVIEW_A63_SUBSCRIBER_TRACE") == "1";
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
            { if (IsEnabled(level)) trace.Enqueue(Stopwatch.GetTimestamp() + " " + role + " " + level + " " + format(state, error) + (error is null ? "" : " " + error)); }
    }
    private sealed class Source(string root, string format, int pages) : IDocumentContentReader, IArchiveLocationProvider, IDocumentImageRotationReader
    {
        internal int Reads;
        private readonly DocumentImageMetadata image = new(1, 1002, new(2026, 10, 1), 1, default, 1, 1, default, 1, format,
            int.TryParse(Environment.GetEnvironmentVariable("DOCVIEW_A63_DECLARED_PAGES"), out int declared) ? declared : pages,
            new FileInfo(ArchiveImagePath.Resolve(root, 1, format)).Length +
                (long.TryParse(Environment.GetEnvironmentVariable("DOCVIEW_A63_DECLARED_BYTES_OFFSET"), out long offset) ? offset : 0), null, "");
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentContentSnapshot?>(document == 1002 ? new(document, 1, false, [image]) : null); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int id, int page, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentImagePage?>(new(image, 0)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int document, int id, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "fixture", root, true)]); }
        public Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata metadata, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>()); }
    }
    private sealed class Notices : IPageCountMismatchOutbox
    {
        internal int Count;
        public Task EnqueueAsync(PageCountMismatchNotice notice, CancellationToken token)
        { token.ThrowIfCancellationRequested(); Interlocked.Increment(ref Count); return Task.CompletedTask; }
    }
}
