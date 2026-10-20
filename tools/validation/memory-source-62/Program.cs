using System.IO;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DocView.Application;
using DocView.Domain;
using DocView.ImagingFixtures;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly Assembly Wpf = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly List<string> Checks = [];
    private static (Window Window, DocumentWindowViewModel Model)? child;
    private static Type Type(string name) => Wpf.GetType("DocView.Presentation.Wpf." + name)!;
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner)!;
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args);
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); Checks.Add(name); }
    private static async Task Wait(Func<bool> ready)
    { for (int n = 0; n < 300; n++) { if (ready()) return; await Task.Delay(30); } throw new TimeoutException("Owned window did not settle."); }
    private static object Construct(Type type, Action<ParameterInfo[], object?[]> configure)
    {
        var constructor = type.GetConstructors(Members).OrderByDescending(value => value.GetParameters().Length).First();
        var parameters = constructor.GetParameters(); var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        configure(parameters, values); return constructor.Invoke(values);
    }
    private static void Set(ParameterInfo[] parameters, object?[] values, string name, object? value)
        => values[Array.FindIndex(parameters, parameter => parameter.Name == name)] = value;

    [STAThread]
    private static int Main(string[] args)
    {
        string root = Path.GetFullPath(args[0]), worker = Path.GetFullPath(args[1]); Directory.CreateDirectory(root);
        string format = args.Length > 2 ? args[2] : "TIF"; bool cache = args.Length > 3 && bool.Parse(args[3]);
        var source = new Source(root, format); var budget = new SourceSnapshotBudget(new());
        var registry = new DocumentSessionRegistry(source, source, () => new ProcessPageRenderer(worker,
            NullLogger<ProcessPageRenderer>.Instance, sourceBudget: budget), NullLogger<DocumentContentCatalog>.Instance,
            fullPageCacheOptions: new(Enabled: cache));
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int result = 1;
        app.Startup += async (_, _) =>
        {
            Window? main = null;
            try
            {
                var archive = new SimulatedArchiveReader();
                var view = new PreviewViewModel(registry, NullLogger<PreviewViewModel>.Instance);
                var model = new ArchiveViewModel(new(archive, NullLogger<ArchiveBrowser>.Instance), view);
                var catalogStore = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
                // Delegate uses the same registry as main; no SQL, browser, mail or production features are composed.
                Window MakeChild(DocumentReadContext context, int id, Action<DatabaseNotification> _)
                {
                    var controller = new DocumentWindowViewModel(context, id, new PreviewViewModel(registry, NullLogger<PreviewViewModel>.Instance),
                        (_, document, _) => Task.FromResult<DocumentDetails?>(new(document, "Synthetic", "Type", "1", null, "", 0, document * 10, default, default)));
                    var window = (Window)Construct(Type("DocumentWindow"), (p, values) =>
                    { Set(p, values, "controller", controller); Set(p, values, "logger", NullLogger.Instance); });
                    child = (window, controller); return window;
                }
                main = (Window)Construct(Type("MainWindow"), (p, values) =>
                {
                    Set(p, values, "model", model); Set(p, values, "demo", true); Set(p, values, "logs", new Logs()); Set(p, values, "logger", NullLogger.Instance);
                    Set(p, values, "catalog", new CatalogViewModel(catalog));
                    Set(p, values, "lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(catalog, kind, text, format, multiple)));
                    var delegateType = p.Single(parameter => parameter.Name == "documentWindowFactory").ParameterType;
                    var invoke = delegateType.GetMethod("Invoke")!;
                    var parameters = invoke.GetParameters().Select(parameter => Expression.Parameter(parameter.ParameterType, parameter.Name)).ToArray();
                    var callback = (Func<DocumentReadContext, int, Action<DatabaseNotification>, Window>)MakeChild;
                    Set(p, values, "documentWindowFactory", Expression.Lambda(delegateType,
                        Expression.Convert(Expression.Invoke(Expression.Constant(callback), parameters), invoke.ReturnType), parameters).Compile());
                });
                main.Show(); var grid = (DataGrid)Field(main, "documents"); await Wait(() => grid.Items.Count > 0 && grid.IsEnabled);
                grid.SelectedItem = grid.Items.Cast<ArchiveDocumentRow>().Single(row => row.DocumentId == 1002);
                await Wait(() => view.ContentDocumentId == 1002 && !view.IsBusy && !view.IsContentBusy && view.Frame is not null);
                int admissions = (int)budget.AdmittedSnapshots;
                main.Activate(); grid.Focus(); Keyboard.Focus(grid); await Task.Delay(100);
                Check((bool)Call(main, "TryExecuteDocumentListShortcut60", Key.W, ModifierKeys.Control)!, "ActualCtrlWRoute");
                await Wait(() => child is { } owned && owned.Model.CanOpenActions && owned.Model.Preview.Frame is not null);
                Check(budget.AdmittedSnapshots == admissions, "MainAndCtrlWShareSnapshot");
                File.Delete(source.PathFor(1002));
                int reads = source.Reads; long bytes = budget.SourceReadBytes, opens = budget.SourceOpenCount;
                await view.GoToPageAsync("3"); await view.RotateAsync(); await view.LoadThumbnailsAsync([0, 1, 2]);
                Check(view.Frame is not null && view.PageIndex == 2, "MainNavigatesAfterSourceDeletion");
                var separate = child!.Value.Model.Preview;
                await separate.GoToPageAsync("2"); await separate.LoadThumbnailsAsync([0, 1, 2]);
                Check(separate.Frame is not null && separate.PageIndex == 1, "CtrlWNavigatesAfterSourceDeletion");
                Check(source.Reads == reads && budget.SourceReadBytes == bytes && budget.SourceOpenCount == opens, "NavigationHasZeroSourceIoAndMetadataReads");
                view.Clear(); Check(budget.ReservedBytes > 0, "OtherWindowKeepsImageAlive");
                await (Task)Call(child.Value.Window, "CloseOwnedAsync")!;
                await Wait(() => budget.ReservedBytes == 0); Check(true, "LastWindowReleasesSnapshot");
                child = null; result = 0;
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(root, "failure.txt"), error.ToString()); }
            finally
            {
                if (child is { } owned) try { await ((Task)Call(owned.Window, "CloseOwnedAsync")!).WaitAsync(TimeSpan.FromSeconds(8)); } catch { result = 1; }
                if (main is not null)
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); main.Closed += (_, _) => closed.TrySetResult();
                    Call(main, "RequestExit"); try { await closed.Task.WaitAsync(TimeSpan.FromSeconds(8)); } catch { result = 1; }
                }
                await registry.DisposeAsync();
                int cacheFiles = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Count(path =>
                    Path.GetExtension(path).ToLowerInvariant() is ".tif" or ".pdf" && !source.FixturePaths.Contains(path));
                File.WriteAllText(Path.Combine(root, "result.json"), JsonSerializer.Serialize(new { Result = result, Format = format, FullPageCache = cache, Checks, budget.SourceOpenCount,
                    budget.SourceReadBytes, budget.PeakBytes, budget.ReservedBytes, SourceCacheFilesCreated = cacheFiles,
                    CacheFileObservation = "Owned fixture directory plus source-pipeline code inspection; not a global filesystem trace", RealSql = false,
                    StandReleased = result == 0 && budget.ReservedBytes == 0 && budget.ActiveReaderProcessIds.Count == 0 }, new JsonSerializerOptions { WriteIndented = true }));
                app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private sealed class Logs : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class Source : IDocumentContentReader, IArchiveLocationProvider, IDocumentImageRotationReader
    {
        private readonly string root;
        private readonly string format;
        private readonly Dictionary<int, DocumentImageMetadata> images = [];
        internal int Reads;
        internal string PathFor(int document) => ArchiveImagePath.Resolve(root, document * 10, format);
        internal HashSet<string> FixturePaths => images.Keys.Select(PathFor).ToHashSet(StringComparer.OrdinalIgnoreCase);
        internal Source(string root, string format)
        {
            this.root = root; this.format = format;
            foreach (int document in new[] { 1001, 1002, 1003, 1004 })
            {
                string path = PathFor(document); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (format == "PDF") FixtureCorpus.WritePdf(path); else FixtureCorpus.WriteTiff(path, 96, 128, 3);
                images[document] = new(document * 10, document, new(2026, 10, 1), 1, default, 1, 1, default, 1, format, 3, new FileInfo(path).Length, null, "");
            }
        }
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext context, int document, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentContentSnapshot?>(images.TryGetValue(document, out var image) ? new(document, image.ImageId, false, [image]) : null); }
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext context, int document, int image, int page, CancellationToken token)
        { Reads++; return Task.FromResult<DocumentImagePage?>(new(images[document], 0)); }
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext context, int document, int image, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([new(1, "synthetic", root, true)]); }
        public Task<IReadOnlyDictionary<int, int>> ReadImageRotationsAsync(DocumentReadContext context, DocumentImageMetadata image, CancellationToken token)
        { Reads++; return Task.FromResult<IReadOnlyDictionary<int, int>>(new Dictionary<int, int>()); }
    }
}
