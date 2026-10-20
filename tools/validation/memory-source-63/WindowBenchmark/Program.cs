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
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args);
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
        void Sample(string stage) => memory.Add(MemorySample.Capture(stage, renderers, Counter("ReservedBytes")));
        var timings = new Dictionary<string, double>(); var hashes = new Dictionary<string, string>(); Window? main = null, child = null;
        DocumentWindowViewModel? separate = null; long managedBefore = GC.GetTotalAllocatedBytes(true);
        PreviewViewModel? inspected = null; string step = "startup";
        bool explicitPageSelectionRecoveredFrame = false;
        bool naturalOpen = Environment.GetEnvironmentVariable("DOCVIEW_A62_NATURAL_OPEN") == "1";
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
                    { Set(parameters, values, "controller", separate); Set(parameters, values, "logger", NullLogger.Instance); });
                    return child;
                }
                var preview = Preview(); inspected = preview; var model = new ArchiveViewModel(new(new SimulatedArchiveReader(), NullLogger<ArchiveBrowser>.Instance), preview);
                var store = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var browser = new CatalogBrowser(store, store, store, store, NullLogger<CatalogBrowser>.Instance);
                main = (Window)Construct(Type("MainWindow"), (parameters, values) =>
                {
                    Set(parameters, values, "model", model); Set(parameters, values, "demo", true); Set(parameters, values, "logs", new Logs()); Set(parameters, values, "logger", NullLogger.Instance);
                    Set(parameters, values, "catalog", new CatalogViewModel(browser));
                    Set(parameters, values, "lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, valueFormat, multiple) => new(browser, kind, text, valueFormat, multiple)));
                    var delegateType = parameters.Single(parameter => parameter.Name == "documentWindowFactory").ParameterType;
                    var invoke = delegateType.GetMethod("Invoke")!; var inputs = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
                    var callback = (Func<DocumentReadContext, int, Action<DatabaseNotification>, Window>)MakeChild;
                    Set(parameters, values, "documentWindowFactory", Expression.Lambda(delegateType,
                        Expression.Convert(Expression.Invoke(Expression.Constant(callback), inputs), invoke.ReturnType), inputs).Compile());
                });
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
                trace.Enqueue(Stopwatch.GetTimestamp()+" UI child-random-start"); watch.Restart(); await separate!.Preview.GoToPageAsync(Math.Max(1, pages / 2).ToString()); timings["child-random-page"] = watch.Elapsed.TotalMilliseconds; trace.Enqueue(Stopwatch.GetTimestamp()+" UI child-random-completed");
                hashes["child-random-page"] = Convert.ToHexString(SHA256.HashData(separate.Preview.Frame!.Pixels));
                watch.Restart(); await preview.GoToPageAsync("1"); timings["main-return"] = watch.Elapsed.TotalMilliseconds;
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
                File.WriteAllText(output, JsonSerializer.Serialize(new { Result = result, Format = format, Pages = pages, Timings = timings, PixelDigests = hashes, Memory = memory, TimestampFrequency = Stopwatch.Frequency,
                    SourceOpens = Counter("SourceOpenCount"), SourceReadBytes = Counter("SourceReadBytes"), PeakSourceBytes = Counter("PeakBytes"),
                    SourceBytesAfterClose = Counter("ReservedBytes"), ManagedAllocatedBytes = GC.GetTotalAllocatedBytes(true) - managedBefore,
                    ParentPrivateBytesAfterClose = current.PrivateMemorySize64, RealSql = false, FullPageCache = false,
                    ExplicitPageSelectionRecoveredFrame = explicitPageSelectionRecoveredFrame,
                    NaturalOpen = naturalOpen,
                    MetadataMismatchNotices = notices.Count,
                    Scope = "Actual main + CtrlW; explicit page1 unless NaturalOpen; UI-thread frame ready, not paint latency; identical shell dimensions; initial image excludes shell creation; OS cache uncontrolled" }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private sealed class Logs : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class Capture<T>(string role) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => true;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? error, Func<TState, Exception?, string> format)
            => trace.Enqueue(Stopwatch.GetTimestamp() + " " + role + " " + level + " " + format(state, error));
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
