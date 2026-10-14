using Expression = System.Linq.Expressions.Expression;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
    private static readonly Assembly Wpf = Assembly.Load("DocView.Presentation.Wpf");
    private static readonly List<string> Checks = [];
    private static readonly Dictionary<int, (Window Window, DocumentWindowViewModel Model)> Children = [];
    private static readonly List<(string Action, int Id, int? Image, Window Owner)> Calls = [];
    private static readonly List<Window> Dialogs = [];
    private static readonly HashSet<Window> ShownDialogs = [];
    private static readonly SimulatedArchiveReader Archive = new();
    private static readonly SimulatedDocumentContent Store = new((_, id, token) =>
    {
        token.ThrowIfCancellationRequested(); Interlocked.Increment(ref Reads);
        return Task.FromResult(Authorized);
    });
    private static int Reads;
    private static bool Authorized = true;
    private static TaskCompletionSource? FactoryEntered, FactoryRelease;
    private static TaskCompletionSource? InitialDetails;
    private static int DetailsReads;
    private static Window? LateDialog;
    private static string Root = "";
    private static Type Type(string name) => Wpf.GetType("DocView.Presentation.Wpf." + name)!;
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner)!;
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args);
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); Checks.Add(name); }
    private static async Task Wait(Func<bool> ready) { for (int n = 0; n < 150; n++) { if (ready()) return; await Task.Delay(30); } throw new TimeoutException("Owned probe did not settle"); }
    private static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
    { yield return parent; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) foreach (var child in Visuals(VisualTreeHelper.GetChild(parent, i))) yield return child; }
    private static object Construct(Type type, Action<ParameterInfo[], object?[]> configure)
    {
        var ctor = type.GetConstructors(Members).OrderByDescending(value => value.GetParameters().Length).First(); var parameters = ctor.GetParameters();
        var values = parameters.Select(p => p.HasDefaultValue ? p.DefaultValue : null).ToArray(); configure(parameters, values); return ctor.Invoke(values);
    }
    private static void Set(ParameterInfo[] p, object?[] values, string name, object? value) => values[Array.FindIndex(p, x => x.Name == name)] = value;
    private static DocumentDetails Details(int id) => new(id, "Документ " + id, "Type", "1", null, "", 0, id * 10, default, default);
    private static PreviewViewModel Preview() => new(new DocumentContentCatalog(Store, Store, new Renderer(), NullLogger<DocumentContentCatalog>.Instance));
    public static Window MakeChild(DocumentReadContext context, int id, Action<DatabaseNotification> publish)
    {
        var model = new DocumentWindowViewModel(context, id, Preview(), async (_, document, token) =>
        {
            DetailsReads++;
            if (document == 1002 && InitialDetails is { } gate) await gate.Task.WaitAsync(token);
            return Authorized ? Details(document) : null;
        });
        var window = (Window)Construct(Type("DocumentWindow"), (p, args) => { Set(p, args, "controller", model); Set(p, args, "logger", NullLogger.Instance); });
        Children[id] = (window, model); return window;
    }
    private static Delegate ChildFactory(Type delegateType)
    {
        var invoke = delegateType.GetMethod("Invoke")!; var args = invoke.GetParameters().Select(p => Expression.Parameter(p.ParameterType, p.Name)).ToArray();
        return Expression.Lambda(delegateType, Expression.Convert(Expression.Call(typeof(Program).GetMethod(nameof(MakeChild))!, args), invoke.ReturnType), args).Compile();
    }
    private static async Task<Window> Feature(string action, Window owner, DocumentReadContext context, int id, DocumentImageMetadata? image, CancellationToken token)
    {
        Calls.Add((action, id, image?.ImageId, owner));
        if (FactoryEntered is { } entered && FactoryRelease is { } release) { entered.TrySetResult(); await release.Task; }
        var dialog = new Window { Title = action + " " + id, Width = 220, Height = 100, ShowInTaskbar = false };
        Dialogs.Add(dialog);
        if (token.IsCancellationRequested) { LateDialog = dialog; return dialog; } // Deliberately ignore cancellation: parent must dispose this late result.
        dialog.Loaded += async (_, _) => { ShownDialogs.Add(dialog); Check(ReferenceEquals(dialog.Owner, owner), "DialogOwner:" + action + ":" + id); await Task.Delay(60); dialog.Close(); };
        return dialog;
    }
    private static Menu Menu(Window window) => Visuals(window).OfType<Menu>().Single(value => AutomationProperties.GetAutomationId(value) == "Document.Menu");
    private static MenuItem Document(Window window) => Menu(window).Items.OfType<MenuItem>().Single(value => AutomationProperties.GetAutomationId(value) == "Menu.Document");
    private static MenuItem Item(Window window, string id)
    { Call(window, "RebuildDocumentMenu61"); return Document(window).Items.OfType<MenuItem>().Single(value => AutomationProperties.GetAutomationId(value) == id); }
    private static async Task Execute(Window window, string id)
    { Call(window, "BeginMenuAction61", id); await ((Task)Field(window, "actionTask")).WaitAsync(TimeSpan.FromSeconds(8)); }
    private static void RegisterAction(Window window, string id, Func<Task> action)
    {
        var method = window.GetType().GetMethod("RegisterMenuAction61", Members)!;
        var type = method.GetParameters()[1].ParameterType;
        var parameter = Expression.Parameter(type.GetMethod("Invoke")!.GetParameters()[0].ParameterType);
        var handler = Expression.Lambda(type, Expression.Invoke(Expression.Constant(action)), parameter).Compile();
        method.Invoke(window, [id, handler]);
    }
    private static async Task Select(Window main, DataGrid grid, int id)
    {
        grid.SelectedItem = grid.Items.Cast<ArchiveDocumentRow>().Single(value => value.DocumentId == id);
        var model = (ArchiveViewModel)Field(main, "model"); await Wait(() => model.Preview!.ContentDocumentId == id && !model.Preview.IsContentBusy && !model.IsBusy);
    }
    [STAThread]
    private static int Main(string[] args)
    {
        Root = Path.GetFullPath(args[0]); Directory.CreateDirectory(Root); int result = 1;
        foreach (int id in new[] { 1001, 1002, 1003, 1004 }) Store.Set(new(id, id * 10, true, [Image(id * 10, id), Image(id * 10 + 1, id)]));
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) =>
        {
            Window? main = null;
            try
            {
                var features = Construct(Type("FeatureEntryPoints"), (p, values) =>
                {
                    Set(p, values, "NativePrint", (Func<Window, DocumentReadContext, DocumentImageMetadata, CancellationToken, Task<Window>>)((owner, origin, image, token) => Feature("Print", owner, origin, image.DocumentId, image, token)));
                    Set(p, values, "NativeElectronicFormPrint", (Func<Window, DocumentReadContext, int, CancellationToken, Task<Window>>)((owner, origin, id, token) => Feature("FormPrint", owner, origin, id, null, token)));
                    Set(p, values, "NativeMailSelection", (Func<Window, DocumentReadContext, int[], DocumentImageMetadata?, CancellationToken, Task<Window>>)((owner, origin, ids, image, token) => Feature("Mail", owner, origin, ids.Single(), image, token)));
                    Set(p, values, "ScannerAdd", (Func<Window, DocumentReadContext, int, CancellationToken, Task<Window>>)((owner, origin, id, token) => Feature("Scanner", owner, origin, id, null, token)));
                    Set(p, values, "NativeArchiveMutation", (Func<Window, DocumentArchiveReviewKind, DocumentReadContext, int, int?, CancellationToken, Task<Window>>)((owner, kind, origin, id, second, token) => Feature("DeleteReview", owner, origin, id, null, token)));
                });
                var work = new ArchiveViewModel(new(Archive, NullLogger<ArchiveBrowser>.Instance), Preview());
                var catalogStore = new SimulatedCatalogStore([], [], new Dictionary<LookupKind, IReadOnlyList<LookupEntry>>(), new CatalogPreferences(1));
                var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
                main = (Window)Construct(Type("MainWindow"), (p, values) =>
                {
                    Set(p, values, "model", work); Set(p, values, "demo", true); Set(p, values, "logs", new Logs()); Set(p, values, "logger", NullLogger.Instance);
                    Set(p, values, "catalog", new CatalogViewModel(catalog)); Set(p, values, "featureEntries", features);
                    Set(p, values, "lookupFactory", (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, text, format, multiple) => new(catalog, kind, text, format, multiple)));
                    Set(p, values, "documentWindowFactory", ChildFactory(p.Single(x => x.Name == "documentWindowFactory").ParameterType));
                });
                main.Show(); var grid = (DataGrid)Field(main, "documents"); await Wait(() => grid.Items.Count > 0 && grid.IsEnabled);
                await Select(main, grid, 1002);
                main.Activate(); grid.Focus(); Keyboard.Focus(grid); await Task.Delay(80);
                InitialDetails = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Check((bool)Call(main, "TryExecuteDocumentListShortcut60", Key.W, ModifierKeys.Control)!, "CtrlWUsesDocumentRoute");
                Check(!Item(Children[1002].Window, "Menu.NativeDocumentDelete").IsEnabled, "LoadingDisablesDocumentCommands");
                InitialDetails.SetResult(); InitialDetails = null;
                await Wait(() => Children.TryGetValue(1002, out var b) && b.Model.CanOpenActions);
                var b = Children[1002]; await Select(main, grid, 1003);
                await (Task)Call(main, "OpenCurrentDocumentAsync")!; await Wait(() => Children.TryGetValue(1003, out var c) && c.Model.CanOpenActions);
                var c = Children[1003]; await Select(main, grid, 1001);
                Check(Children.Count == 2, "EquivalentOpenCommandCreatesOwnWindow");
                Check(Menu(b.Window).Items.OfType<MenuItem>().Select(x => x.Header!.ToString()).SequenceEqual(new[] { "Документ", "Заметки", "Связать..." }), "LegacySubFormRoots");
                Check(!Document(b.Window).Items.OfType<MenuItem>().Any(x => AutomationProperties.GetAutomationId(x) is "Menu.Search" or "Menu.Exit" or "Menu.NewWindow"), "GlobalArchiveCommandsExcluded");
                await Execute(b.Window, "Menu.Print"); await Execute(c.Window, "Menu.Print");
                await Execute(b.Window, "Menu.Email"); await Execute(c.Window, "Menu.NativeDocumentDelete"); await Execute(b.Window, "Menu.ScannerAdd");
                Check(Calls.Select(x => x.Id).SequenceEqual(new[] { 1002, 1003, 1002, 1003, 1002 }), "TwoViewersNeverUseMainSelection");
                Check(Calls[0].Image == 10020 && Calls[1].Image == 10030, "EachViewerUsesItsOwnImage");
                await b.Model.Preview.SelectVariantAsync(new(ContentVariantKind.Image, 10021)); await Execute(b.Window, "Menu.Print");
                Check(Calls[^1].Image == 10021, "ImageSwitchChangesOnlyThisWindowTarget");
                await b.Model.Preview.SelectVariantAsync(new(ContentVariantKind.ElectronicData, 1002)); await Execute(b.Window, "Menu.Print");
                Check(Calls[^1].Action == "FormPrint" && Calls[^1].Id == 1002 && Calls[^1].Image is null, "ElectronicFormPrintUsesDocumentPort");
                await b.Model.Preview.SelectVariantAsync(new(ContentVariantKind.Image, 10020));
                await Select(main, grid, 1002); main.Activate(); await Task.Delay(100);
                var mainDocument = (MenuItem)((System.Collections.IDictionary)Field(main, "legacyMenuCommands"))["Menu.Document"]!;
                Call(main, "RebuildLegacyDocumentMenu", mainDocument);
                var common = new[] { "Menu.ScannerAdd", "Menu.NativeRendition", "Menu.AddForm", "Menu.Properties", "Menu.Email", "Menu.ArchiveImageOutput", "Menu.NativeDocumentDelete" };
                var comparison = common.Select(id =>
                {
                    var mainItem = mainDocument.Items.OfType<MenuItem>().Single(item => AutomationProperties.GetAutomationId(item) == id);
                    var ownItem = Item(b.Window, id);
                    return new { Id = id, MainEnabled = mainItem.IsEnabled, SeparateEnabled = ownItem.IsEnabled };
                }).ToArray();
                File.WriteAllText(Path.Combine(Root, "same-document-menu.json"), JsonSerializer.Serialize(comparison, new JsonSerializerOptions { WriteIndented = true }));
                Check(comparison.All(item => item.MainEnabled == item.SeparateEnabled), "SameDocumentMainAndSeparateCommandAvailability");
                await Select(main, grid, 1001); b.Window.Activate();
                await Task.Delay(400);
                int reads = Reads;
                for (int n = 0; n < 8; n++) { Call(b.Window, "RebuildDocumentMenu61"); Call(c.Window, "RebuildDocumentMenu61"); b.Window.Activate(); c.Window.Activate(); }
                await Task.Delay(500); Check(Reads == reads, "MenuAndFocusPerformNoContentReads");
                int printed = Calls.Count;
                Check(!(bool)Call(b.Window, "TryExecuteDocumentMenuShortcut61", Key.P, ModifierKeys.Control, new TextBox())!, "ShortcutPreservesTextEditing");
                Check((bool)Call(b.Window, "TryExecuteDocumentMenuShortcut61", Key.P, ModifierKeys.Control, b.Window)!, "CtrlPUsesOwnedPrintCommand");
                Check(!(bool)Call(b.Window, "TryExecuteDocumentMenuShortcut61", Key.P, ModifierKeys.Control, b.Window)!, "DuplicateShortcutRefusedWhilePending");
                await ((Task)Field(b.Window, "actionTask")).WaitAsync(TimeSpan.FromSeconds(8));
                Check(Calls.Count == printed + 1 && Calls[^1].Id == 1002, "ShortcutExecutesExactlyOnceForB");
                int sent = 0; RegisterAction(b.Window, "Archive.SendMessage", () => { sent++; return Task.CompletedTask; });
                Check((bool)Call(b.Window, "TryExecuteDocumentMenuShortcut61", Key.F7, ModifierKeys.None, b.Window)! && sent == 1, "F7UsesMessageCommand");
                int properties = 0; RegisterAction(b.Window, "Menu.Properties", () => { properties++; return Task.CompletedTask; });
                Check((bool)Call(b.Window, "TryExecuteDocumentMenuShortcut61", Key.F6, ModifierKeys.None, b.Window)! && properties == 1, "F6UsesOwnedPropertiesCommand");
                int beforeRefresh = DetailsReads;
                var refreshKey = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(c.Window), 0, Key.F5) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                c.Window.RaiseEvent(refreshKey); await Wait(() => c.Model.CanOpenActions); await Task.Delay(80);
                Check(refreshKey.Handled && DetailsReads == beforeRefresh + 1, "F5RefreshesExactlyOnce");
                await Execute(b.Window, "Document.CopyId"); Check(Clipboard.GetText() == "1002", "ClipboardUsesWindowDocument");
                Authorized = false; await c.Model.RefreshAsync(); Check(!Item(c.Window, "Menu.NativeDocumentDelete").IsEnabled, "RevokedDocumentDisablesActions"); Authorized = true;
                await c.Model.RefreshAsync(); Check(Item(c.Window, "Menu.NativeDocumentDelete").IsEnabled, "RefreshRestoresAdmittedActions");
                FactoryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously); FactoryRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Call(c.Window, "BeginMenuAction61", "Menu.Print"); await FactoryEntered.Task.WaitAsync(TimeSpan.FromSeconds(4));
                await c.Model.Preview.SelectVariantAsync(new(ContentVariantKind.Image, 10031)); FactoryRelease.SetResult();
                await ((Task)Field(c.Window, "actionTask")).WaitAsync(TimeSpan.FromSeconds(8));
                Check(!ShownDialogs.Contains(Dialogs[^1]) && Calls[^1].Image == 10030, "StaleImageAfterAwaitClosesUnshownDialog");
                FactoryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously); FactoryRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Call(c.Window, "BeginMenuAction61", "Menu.Print"); await FactoryEntered.Task.WaitAsync(TimeSpan.FromSeconds(4));
                await c.Model.Preview.ChangePageAsync(1); FactoryRelease.SetResult();
                await ((Task)Field(c.Window, "actionTask")).WaitAsync(TimeSpan.FromSeconds(8));
                Check(!ShownDialogs.Contains(Dialogs[^1]) && c.Model.Preview.PageIndex == 1, "StalePageAfterAwaitClosesUnshownDialog");
                FactoryEntered = new(TaskCreationOptions.RunContinuationsAsynchronously); FactoryRelease = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Call(b.Window, "BeginMenuAction61", "Menu.Print"); await FactoryEntered.Task.WaitAsync(TimeSpan.FromSeconds(4));
                Check(!Item(b.Window, "Menu.Email").IsEnabled, "PendingActionDisablesConflictingCommands");
                var close = (Task)Call(b.Window, "CloseOwnedAsync")!; await Task.Delay(40);
                await Select(main, grid, 1004); FactoryRelease.SetResult(); await close.WaitAsync(TimeSpan.FromSeconds(8));
                Check(LateDialog is { IsVisible: false } && (bool)Field(b.Window, "closing"), "LateDialogIsClosedAfterOwnerClose");
                Check(Calls[^1].Id == 1002, "LateCompletionNeverRetargetsToNewMainDocument");
                Check(Children[1003].Model.CanOpenActions, "OtherViewerSurvivesClose");
                result = 0;
            }
            catch (Exception error) { File.WriteAllText(Path.Combine(Root, "failure.txt"), error.ToString()); }
            finally
            {
                FactoryRelease?.TrySetResult();
                InitialDetails?.TrySetResult();
                foreach (var child in Children.Values) try { await ((Task)Call(child.Window, "CloseOwnedAsync")!).WaitAsync(TimeSpan.FromSeconds(10)); } catch { result = 1; }
                if (main is not null)
                {
                    var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    main.Closed += (_, _) => closed.TrySetResult(); Call(main, "RequestExit");
                    try { await closed.Task.WaitAsync(TimeSpan.FromSeconds(10)); } catch { result = 1; }
                }
                File.WriteAllText(Path.Combine(Root, "result.json"), JsonSerializer.Serialize(new { Result = result, Checks, RealSql = false, RealSmtp = false, StandReleased = true }, new JsonSerializerOptions { WriteIndented = true })); app.Shutdown(result);
            }
        };
        app.Run(); return result;
    }
    private static DocumentImageMetadata Image(int id, int doc) => new(id, doc, new DateTime(2026, 10, 1), 1, default, 1, 1, default, 1, "TIF", 3, 1000, null, "");
    private sealed class Renderer : IImagePageRenderer, IThumbnailImagePageRenderer
    {
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token) => Task.FromResult(new PageFrame(3, 1, 1, [255, 255, 255, 255], 0));
        public async Task<PageFrame> RenderThumbnailAsync(DocumentImage image, int page, int width, int height, int rotation, CancellationToken token) => (await RenderAsync(image, page, width, height, rotation, token)) with { Purpose = PageRenderPurpose.Thumbnail };
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private sealed class Logs : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
