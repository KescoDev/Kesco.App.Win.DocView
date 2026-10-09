using System.Diagnostics;
using System.IO;
using Expression = System.Linq.Expressions.Expression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Browser.Wpf;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Imaging.Contracts;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

internal static class Program
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private static readonly Assembly Views = typeof(IncomingFilesWindow).Assembly;
    private static readonly HashSet<string> Origins = ["https://forms.example.test"];
    private static readonly List<string> checks = [];
    private static readonly List<Display> displays = [];
    private static readonly Ports ports = new();
    private static bool constructionFailure;
    private static int forbiddenWrites;
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--stdio"]) return Worker();
        if (args.Length < 1) return 2;
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; int exit = 1;
        app.Startup += async (_, _) =>
        {
            string? failure = null;
            try { await RunAsync(); exit = 0; }
            catch (Exception error) { failure = error.GetType().Name; Console.Error.WriteLine(error); }
            finally
            {
                try { foreach (Window window in app.Windows.Cast<Window>().Reverse().ToArray()) window.Close(); await WaitAsync(() => app.Windows.Count == 0); }
                catch (Exception error) { failure ??= error.GetType().Name; exit = 1; }
                foreach (var display in displays) if (!display.ExitProven) { exit = 1; failure ??= "OwnedHelperExitUnproven"; }
                File.WriteAllText(Path.Combine(args[0], "post-save.json"), JsonSerializer.Serialize(new
                {
                    Success = exit == 0, Scope = "ActualMainFormsMutationAndPrintChooserWindowsNativeBrowserJobPrivateStdioChildHwndControlledReadSqlMutationJournalPortsAndSyntheticLoadedPageNoHtmlRendererOrDatabaseWrites",
                    Checks = checks, FailureType = failure, ForbiddenWrites = forbiddenWrites, RemainingOwnWindows = app.Windows.Count,
                    Helpers = displays.Select(x => new { x.Pid, x.Birth, x.Session, x.Shows, x.ExitProven }),
                    WpfSha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Views.Location)))
                }, new JsonSerializerOptions { WriteIndented = true })); app.Shutdown(exit);
            }
        };
        app.Run(); return exit;
    }
    private static async Task RunAsync()
    {
        var archiveReader = new SimulatedArchiveReader(); using var catalogStore = CatalogDemo.Create(archiveReader);
        var catalog = new CatalogBrowser(catalogStore, catalogStore, catalogStore, catalogStore, NullLogger<CatalogBrowser>.Instance);
        var mainType = Views.GetType("DocView.Presentation.Wpf.MainWindow", true)!;
        var ctor = mainType.GetConstructors(Private).Single(); var formParameter = ctor.GetParameters().Single(x => x.Name == "formWorkflowFactory");
        var parameters = formParameter.ParameterType.GetGenericArguments().Take(2).Select(Expression.Parameter).ToArray();
        var call = Expression.Call(typeof(Program).GetMethod(nameof(CreateForm), BindingFlags.Static | BindingFlags.NonPublic)!,
            Expression.Convert(parameters[0], typeof(object)), Expression.Convert(parameters[1], typeof(Window)));
        var factory = Expression.Lambda(formParameter.ParameterType, Expression.Convert(call, formParameter.ParameterType.GetGenericArguments()[2]), parameters).Compile();
        var values = new Dictionary<string, object?>
        {
            ["model"] = new ArchiveViewModel(new(archiveReader, NullLogger<ArchiveBrowser>.Instance)), ["demo"] = true,
            ["logs"] = new Noop(), ["logger"] = NullLogger.Instance, ["catalog"] = new CatalogViewModel(catalog), ["formWorkflowFactory"] = factory,
            ["lookupFactory"] = (Func<LookupKind, string, LookupValueFormat, bool, LookupViewModel>)((kind, value, format, multiple) => new(catalog, kind, value, format, multiple))
        };
        var main = (Window)ctor.Invoke(ctor.GetParameters().Select(p => values.TryGetValue(p.Name!, out var value) ? value : p.DefaultValue).ToArray()); main.Show();
        await WaitAsync(() => !(bool)mainType.GetField("initializingWorkspace", Private)!.GetValue(main)!);
        Require(new WindowInteropHelper(main).Handle != 0, "ActualMainHwnd");
        var workspace = (ArchiveWorkspaceViewModel)mainType.GetField("workspace", Private)!.GetValue(main)!; var originalContext = workspace.ReadContext;
        var selection = workspace.CaptureMessageSelection();
        Task<CommittedSaveFormResult> Open(CancellationToken token = default) => (Task<CommittedSaveFormResult>)mainType.GetMethod("OpenSavedFormHandoffAsync", Private)!.Invoke(main, [new DocumentSaveIdentities(1, 51), false, token])!;
        var result = await Open(); var display = displays.Single(); Console.WriteLine($"Initial route: {result.Route.State}; owned={result.OwnershipRegistered}; reads={ports.Reads}");
        Require(result.OwnershipRegistered && result.Route.State == ElectronicFormRouteState.EditorOpened && !result.Route.PersistedFormConfirmed, "LoadedOwnedRouteIsNotPersistedSave");
        Require(display.Pid > 0 && display.ChildHwnd != 0, "ActualJobPrivateStdioAndEmbeddedChildHwnd");
        result = await Open(); Require(result.Route.Accepted && displays.Count == 1 && display.Shows == 1 && ports.Reads >= 2, "RepeatedRequestReauthorizesWithoutLosingUnsavedBrowser");
        ports.Url = "https://forms.example.test/changed"; result = await Open();
        Require(result.Route.State == ElectronicFormRouteState.Conflict && display.ExitProven && FeatureCount(main) == 0, "ChangedRouteRefusesAndDrainsOwnHelper");
        ports.Url = ""; result = await Open(); Require(result.Route.State == ElectronicFormRouteState.Unavailable && displays.Last().Pid == 0 && FeatureCount(main) == 0, "MissingUrlCannotBecomeVisibleSuccess");
        constructionFailure = true; result = await Open(); constructionFailure = false;
        Require(result.Route.State == ElectronicFormRouteState.Failed && !result.OwnershipRegistered && FeatureCount(main) == 0, "ConstructionFailureBeforeOwnership");
        ports.Url = "https://forms.example.test/edit"; ports.Denied = true; result = await Open(); ports.Denied = false;
        Require(result.Route.State == ElectronicFormRouteState.Denied && FeatureCount(main) == 0, "RevokedAuthorityRefusesBeforeHostStart");
        ports.Block = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using (var cancellation = new CancellationTokenSource())
        {
            var opening = Open(cancellation.Token); await ports.Block.Task.WaitAsync(TimeSpan.FromSeconds(5)); cancellation.Cancel(); result = await opening;
            Require(result.Route.State == ElectronicFormRouteState.Cancelled && FeatureCount(main) == 0 && ports.ReadDrained, "CancellationJoinsActualWindowInitialization");
        }
        ports.Block = null; result = await Open(); display = displays.Last();
        Require(result.Route.Accepted, "SecondOwnedHelperAccepted"); display.KillOwn();
        await WaitAsync(() => display.ExitProven && FeatureCount(main) == 0);
        var feedback = (TextBlock)mainType.GetField("nativeSaveFeedback", Private)!.GetValue(main)!;
        Require(feedback.Visibility == Visibility.Visible && feedback.Text.Contains("Повторять"), "LateHelperExitObservedWithCommittedSaveRetained");
        Require(originalContext == workspace.ReadContext && selection.SequenceEqual(workspace.CaptureMessageSelection()) && forbiddenWrites == 0, "CapturedOptionalRoutePreservesMainSelectionAndDoesNotReplaySave");
        await ViewerAsync(main);
        await NativeFormsUiProof.RunAsync(main, checks);
        ports.Block = new(TaskCreationOptions.RunContinuationsAsynchronously); var pending = Open(); await ports.Block.Task.WaitAsync(TimeSpan.FromSeconds(5)); main.Close(); result = await pending;
        await WaitAsync(() => !main.IsVisible); Require(result.Route.State == ElectronicFormRouteState.Cancelled && ports.ReadDrained, "ParentCloseCancelsAndDrainsOwnedForm");
    }
    private static async Task ViewerAsync(Window owner)
    {
        var facts = new ViewerPorts(); var preview = new PreviewViewModel(new DocumentContentCatalog(facts, facts, facts, NullLogger<DocumentContentCatalog>.Instance));
        var scope = new DocumentLinkScope(new DocumentNodeContext(1), 1);
        var controller = new DocumentWindowViewModel(scope.Origin, 1, preview, (_, _, token) =>
        {
            token.ThrowIfCancellationRequested(); return Task.FromResult(facts.Denied ? null : new DocumentDetails(1, "Captured document", "Type", "1", null, "", 0, null, DateTime.Now, DateTime.Now));
        });
        var type = Views.GetType("DocView.Presentation.Wpf.DocumentWindow", true)!;
        var ctor = type.GetConstructors(Private).Single(); var values = new Dictionary<string, object?> { ["controller"] = controller, ["forms"] = null, ["configuration"] = null, ["logger"] = NullLogger.Instance };
        var window = (Window)ctor.Invoke(ctor.GetParameters().Select(p => values.TryGetValue(p.Name!, out var value) ? value : p.DefaultValue).ToArray()); window.Owner = owner; window.Show();
        Task Select() => (Task)type.GetMethod("SelectElectronicFormAsync", Private)!.Invoke(window, [scope, CancellationToken.None])!;
        await Select(); Require(preview.SelectedVariant == new DocumentContentKey(ContentVariantKind.ElectronicData, 1), "NewCapturedViewerSelectsActualElectronicVariant");
        facts.HasForm = false;
        try { await Select(); throw new InvalidOperationException("Deleted form accepted"); } catch (DocumentContentException) { }
        Require(!preview.Variants.Any(x => x.Key.Kind == ContentVariantKind.ElectronicData), "ReusedViewerRefreshesDeletedFormCatalog");
        facts.HasForm = true; await Select(); Require(preview.SelectedVariant == new DocumentContentKey(ContentVariantKind.ElectronicData, 1), "ReusedViewerRefreshesNewlyPersistedForm");
        facts.Denied = true;
        try { await Select(); throw new InvalidOperationException("Revoked viewer accepted"); } catch (DocumentContentException) { }
        Require(controller.Details is null && preview.Variants.Count == 0, "ReusedViewerReauthorizationClearsStaleDetailsAndVariant");
        window.Close(); await WaitAsync(() => !window.IsVisible);
    }
    private sealed class ViewerPorts : IDocumentContentReader, IArchiveLocationProvider, IImagePageRenderer
    {
        internal bool HasForm = true, Denied;
        public Task<DocumentContentSnapshot?> ReadAsync(DocumentReadContext origin, int document, CancellationToken token) => Task.FromResult(Denied ? null : new DocumentContentSnapshot(document, null, HasForm, []));
        public Task<DocumentImagePage?> ReadPageAsync(DocumentReadContext origin, int document, int image, int page, CancellationToken token) => Task.FromResult<DocumentImagePage?>(null);
        Task<IReadOnlyList<ArchiveImageLocation>?> IArchiveLocationProvider.ReadAsync(DocumentReadContext origin, int document, int image, CancellationToken token) => Task.FromResult<IReadOnlyList<ArchiveImageLocation>?>([]);
        public Task<PageFrame> RenderAsync(DocumentImage image, int page, int width, int height, int turns, CancellationToken token) { forbiddenWrites++; throw new InvalidOperationException("Electronic form has no raster"); }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
    private static int FeatureCount(Window main) => ((System.Collections.IDictionary)main.GetType().GetField("featureWindows", Private)!.GetValue(main)!).Count;
    private static Window CreateForm(object request, Window owner)
    {
        if (constructionFailure) throw new InvalidOperationException("Controlled constructor failure");
        var scope = (DocumentLinkScope)request.GetType().GetProperty("Scope")!.GetValue(request)!;
        var type = Views.GetType("DocView.Presentation.Wpf.ElectronicFormWorkflowWindow", true)!;
        var service = new DocumentPropertyService(ports, NullLogger<DocumentPropertyService>.Instance);
        var editorService = new ElectronicFormEditorService(service, ports, new ElectronicFormNavigationPolicy(), NullLogger<ElectronicFormEditorService>.Instance);
        var window = (Window)type.GetConstructors(Private).Single().Invoke([Origins, NullLogger.Instance, false,
            (Func<IElectronicFormEditorInteraction, ElectronicFormEditorViewModel>)(interaction => { var model = new ElectronicFormEditorViewModel(editorService, interaction, scope.Origin, scope.DocumentId, false, false, Guid.Empty, null, Origins, NullLogger<ElectronicFormEditorViewModel>.Instance); model.PropertyChanged += (_, _) => Console.WriteLine($"Route {model.LastRouteResult.State}: {model.Status}"); return model; }),
            null, (Func<int, CancellationToken, Task>)((_, token) => { token.ThrowIfCancellationRequested(); throw new DocumentContentException("No synthetic persisted form"); }),
            (Func<int, CancellationToken, Task>)((_, _) => Task.CompletedTask),
            (Func<ContentControl, IElectronicFormDisplay>)(surface => { var display = new Display(surface); displays.Add(display); return display; })]);
        window.Owner = owner; return window;
    }
    private static async Task WaitAsync(Func<bool> done)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        while (!done()) { deadline.Token.ThrowIfCancellationRequested(); await Task.Delay(25, deadline.Token); }
    }
    private static void Require(bool condition, string name) { if (!condition) throw new InvalidOperationException(name); checks.Add(name); }
    private sealed class Noop : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
    private sealed class Ports : IDocumentPropertyStore, IElectronicFormReader
    {
        internal bool Denied, ReadDrained; internal string Url = "https://forms.example.test/edit"; internal int Reads;
        internal TaskCompletionSource? Block;
        public async Task<DocumentPropertySnapshot?> ReadAsync(DocumentReadContext origin, int document, CancellationToken token)
        {
            if (Block is { } block) { ReadDrained = false; block.TrySetResult(); try { await Task.Delay(Timeout.Infinite, token); } finally { ReadDrained = true; } }
            token.ThrowIfCancellationRequested(); if (Denied) return null;
            DateTime audit = new(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
            return new(1, 1, new(10, "Title", "AB-123", new DateOnly(2026, 10, 3), false, "Description"), new DateTime(2026, 10, 3), 1, 1, audit, audit,
                [new(1, 11, 0, 1, audit, false), new(2, 12, 0, 1, audit, false)], [], false, true, 0, DocumentPropertyFields.All);
        }
        public Task<DocumentPropertyFacts?> ReadFactsAsync(DocumentReadContext origin, int document, DocumentPropertyDraft draft, CancellationToken token) => Task.FromResult<DocumentPropertyFacts?>(new(10, true, false, true));
        public Task<DocumentPropertyWrite> SaveAsync(DocumentReadContext origin, DocumentPropertyReview review, CancellationToken token) { forbiddenWrites++; throw new InvalidOperationException("Forbidden fixture write"); }
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext origin, int document, CancellationToken token) { Reads++; return Task.FromResult<ElectronicFormMetadata?>(new(1, 10, false, true, Url)); }
    }
    private sealed class Display(ContentControl surface) : IElectronicFormDisplay
    {
        internal int Pid, Session, Shows; internal DateTime Birth; internal nint ChildHwnd; internal bool ExitProven = true;
        private NativeBrowserView? browser; private Process? helper, exitPin;
        private readonly IElectronicFormDisplay actual = (IElectronicFormDisplay)Views.GetType("DocView.Presentation.Wpf.ElectronicFormDisplay", true)!
            .GetConstructors(Private | BindingFlags.Public).Single().Invoke([surface, Environment.ProcessPath!, Origins, NullLogger.Instance, null]);
        public event Action<ElectronicFormDisplayState>? StateChanged;
        public async Task ShowAsync(Uri uri, CancellationToken token)
        {
            Shows++; actual.StateChanged += State;
            await actual.ShowAsync(uri, token); browser = (NativeBrowserView)surface.Content;
            var owned = typeof(NativeBrowserView).GetField("process", Private)!.GetValue(browser)!;
            helper = (Process)owned.GetType().GetField("process", Private)!.GetValue(owned)!;
            Pid = helper.Id; Birth = helper.StartTime.ToUniversalTime(); Session = helper.SessionId; ExitProven = false;
            exitPin = Process.GetProcessById(Pid); _ = exitPin.Handle;
            EnumWindowsForProcess(new WindowInteropHelper(Window.GetWindow(surface)!).Handle);
        }
        private void EnumWindowsForProcess(nint root) => EnumChildWindows(root, (handle, _) => { GetWindowThreadProcessId(handle, out uint pid); if (pid == Pid) ChildHwnd = handle; return true; }, 0);
        internal void KillOwn() { var captured = helper ?? throw new InvalidOperationException("Own helper absent"); if (captured.Id != Pid || captured.StartTime.ToUniversalTime() != Birth || captured.SessionId != Session) throw new InvalidOperationException("Own helper identity changed"); captured.Kill(); }
        public async Task ClearAsync(CancellationToken token)
        {
            if (browser is null) { await actual.ClearAsync(token); return; }
            // Exit is proved while the held Process is still live; NativeBrowser.Dispose disposes its internal Process.
            using var exitIdentity = exitPin;
            await actual.ClearAsync(token); actual.StateChanged -= State;
            if (exitIdentity is not null) { await exitIdentity.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5)); ExitProven = exitIdentity.HasExited; }
            browser = null; helper = null; exitPin = null; surface.Content = null;
        }
        private void State(ElectronicFormDisplayState state) => StateChanged?.Invoke(state);
    }
    // Controlled worker implements the original private browser wire protocol with a real child HWND.
    // It acknowledges a synthetic Loaded page; it is neither HTML rendering nor a production fallback.
    private static int Worker()
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; nint child = 0;
        app.Startup += async (_, _) =>
        {
            try
            {
                var input = Console.OpenStandardInput(); var output = Console.OpenStandardOutput();
                while (true)
                {
                    var command = await BrowserProtocol.ReadAsync<BrowserCommand>(input, CancellationToken.None); if (command is null) break; command.Validate();
                    BrowserState state = BrowserState.Ready;
                    if (command.Kind == BrowserCommandKind.Open)
                    {
                        GetWindowThreadProcessId((nint)command.ParentHandle, out uint pid);
                        if (pid != command.ParentProcessId) throw new InvalidDataException("Owner mismatch");
                        child = CreateWindowExW(0, "STATIC", "Controlled form", 0x40000000 | 0x10000000, 0, 0, command.Width, command.Height, (nint)command.ParentHandle, 0, 0, 0);
                        if (child == 0) throw new InvalidOperationException("Child HWND creation failed");
                    }
                    else if (command.Kind == BrowserCommandKind.Navigate) state = BrowserOrigins.Allows(command.Address!, Origins) ? BrowserState.Loaded : BrowserState.Blocked;
                    else if (command.Kind == BrowserCommandKind.Close) state = BrowserState.Closed;
                    await BrowserProtocol.WriteAsync(output, new BrowserNotice(BrowserProtocol.Version, command.Id, state), CancellationToken.None);
                    if (state == BrowserState.Closed) break;
                }
            }
            catch (EndOfStreamException) { }
            catch { app.Shutdown(1); return; }
            finally { if (child != 0) DestroyWindow(child); }
            app.Shutdown(0);
        }; return app.Run();
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern nint CreateWindowExW(uint exStyle, string className, string name, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint handle);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint handle, out uint pid);
    private delegate bool EnumCallback(nint handle, nint parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint handle, EnumCallback callback, nint parameter);
}
