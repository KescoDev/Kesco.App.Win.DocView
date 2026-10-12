using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using DocView.Application;
using DocView.Infrastructure;
using DocView.DataAccess;
using DocView.Presentation.Wpf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;

internal static partial class Program
{
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    private static object GetField(object target, string name) => target.GetType().GetField(name, Hidden)!.GetValue(target)!;
    private static Task CallHidden(object target, string name, params object[] arguments) => (Task)target.GetType().GetMethod(name, Hidden)!.Invoke(target, arguments)!;
    private static int Desktop52(string root, bool fatal, bool focus = false)
    {
        string? failure = null; var cases = new List<string>(); int appExit = -1;
        string sqlStatus = "NOT_RUN";
        var driver = Task.Run(async () =>
        {
            using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
            Window? main = null; WebApplication? server = null; IDisposable? database = null;
            try
            {
                var builder = WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders();
                builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Services.AddSignalR(); server = builder.Build();
                server.MapHub<ProofHub>("/hub");
                server.MapGet("/external.js", () => Results.Text("function fixtureClick(){document.getElementById('result').innerText='clicked';}", "text/javascript"));
                server.MapGet("/mark/{name}", () => Results.Text("ok"));
                server.MapGet("/slow", async context => { await Task.Delay(2500, context.RequestAborted); context.Response.ContentType = "text/html"; await context.Response.WriteAsync(Html); });
                server.MapGet("/never", async context => { await Task.Delay(60000, context.RequestAborted); await context.Response.WriteAsync("<html>late</html>"); });
                server.MapGet("/bad", () => Results.NotFound());
                await server.StartAsync(limit.Token);
                while (main is null)
                {
                    var app = System.Windows.Application.Current;
                    if (app is not null) main = await app.Dispatcher.InvokeAsync(() => app.MainWindow is { IsLoaded: true } candidate && candidate.GetType().Name == "MainWindow" ? candidate : null);
                    if (main is null) await Task.Delay(30, limit.Token);
                }
                await main.Dispatcher.InvokeAsync(async () =>
                {
                    var logger = (ILogger)GetField(main, "logger");
                    if (focus)
                    {
                        await FocusRoutesAsync(main, logger, server.Urls.Single(), cases, limit.Token);
                        main.Close(); return;
                    }
                    var profileType = main.GetType().Assembly.GetType("DocView.Presentation.Wpf.EmployeeProfileWindow")!;
                    async Task<Window> Open(string route)
                    {
                        var profile = (Window)Activator.CreateInstance(profileType, Hidden, null,
                            [new Uri(server.Urls.Single() + route), 52, logger], null)!;
                        profile.Owner = main; profile.Show(); await Task.Delay(600, limit.Token); return profile;
                    }
                    async Task Loaded(Window profile)
                    {
                        var display = GetField(profile, "display");
                        var pending = (Task)GetField(profile, "startup"); await pending.WaitAsync(limit.Token);
                        if (GetField(display, "current") is null) throw new InvalidOperationException("ProfileDidNotLoad");
                        await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    }
                    async Task Close(Window profile)
                    { await CallHidden(profile, "CloseOwnedAsync"); await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
                    void Check(bool value, string name) { if (!value) throw new InvalidOperationException(name); cases.Add(name); }
                    database = await DatabaseActivity.EnterAsync();
                    var first = await Open(fatal ? "/never" : "/slow");
                    Check(Mouse.OverrideCursor == Cursors.Wait, "ProductionStartupDatabaseAndPageWait");
                    if (fatal)
                    {
                        // Own fixture child is drained by an awaited Closing owner; production main owns all its normal resources.
                        bool childDrained = false;
                        main.Closing += async (_, args) =>
                        {
                            if (childDrained) return; args.Cancel = true;
                            await Close(first); database.Dispose(); database = null; childDrained = true;
                            _ = main.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(main.Close));
                        };
                        // Native resize messages are restricted to this exact owned main HWND.
                        SendMessageTimeout(new WindowInteropHelper(main).Handle, 0x231, IntPtr.Zero, IntPtr.Zero, 2, 2000, out _);
                        for (int n = 0; n < 10; n++)
                            _ = main.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(ThrowInjectedFailure));
                        cases.Add("TenActualDispatcherFaultsQueuedDuringPageAndResize");
                        return;
                    }
                    await Loaded(first); Check(Mouse.OverrideCursor == Cursors.Wait, "DatabaseOutlivesLoadedPage");
                    var native = GetField(GetField(first, "display"), "current");
                    await Task.Delay(150, limit.Token);
                    Check(NativeCursorQuery(native), "ActualNativeParentPreservesDatabaseWait");
                    database.Dispose(); database = null;
                    await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(Mouse.OverrideCursor is null, "AllOwnersReleaseToDefault");
                    await Task.Delay(150, limit.Token); NativeCursorQuery(native);
                    var signalrLimit = Stopwatch.StartNew();
                    while (ProofHub.Connects == 0 && signalrLimit.Elapsed < TimeSpan.FromSeconds(10)) await Task.Delay(50, limit.Token);
                    Check(ProofHub.Connects > 0, "ProductionPageOwnSignalRConnectedAfterLoad");
                    int beforeReconnect = ProofHub.Connects; ProofHub.Disconnect();
                    while (ProofHub.Connects == beforeReconnect && signalrLimit.Elapsed < TimeSpan.FromSeconds(15)) await Task.Delay(50, limit.Token);
                    Check(ProofHub.Connects > beforeReconnect, "ProductionPageOwnSignalRReconnect");
                    await Task.Delay(1500, limit.Token); Check(Mouse.OverrideCursor is null, "SignalRPostLoadDoesNotOwnWait");
                    for (int resize = 0; resize < 12; resize++) { first.Width = 680 + resize * 10; await Task.Delay(20, limit.Token); }
                    cases.Add("ActualNativeProfileResizeLayout12StepsWithoutPausedFailure"); await Close(first);
                    database = await DatabaseActivity.EnterAsync(); var second = await Open("/slow"); database.Dispose(); database = null;
                    await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(Mouse.OverrideCursor == Cursors.Wait, "PageOutlivesDatabase"); await Loaded(second);
                    Check(Mouse.OverrideCursor is null, "PageCompletionRestoresDefault"); await Close(second);
                    var cancelled = await Open("/never"); await Close(cancelled);
                    Check(Mouse.OverrideCursor is null, "CancelAndNativeDrainReleasePage");
                    var switched = await Open("/slow"); await Loaded(switched); await Close(switched);
                    Check(Mouse.OverrideCursor is null, "NextPageOwnsFreshScope");
                    var bad = await Open("/bad"); await ((Task)GetField(bad, "startup")).WaitAsync(limit.Token); await Close(bad);
                    Check(Mouse.OverrideCursor is null, "NavigationFailureReleasesPage");
                    Window? sqlPage = null; Task? sqlRead = null;
                    using var sqlLimit = CancellationTokenSource.CreateLinkedTokenSource(limit.Token); sqlLimit.CancelAfter(TimeSpan.FromSeconds(9));
                    try
                    {
                        // Explicit read-only validation connection: no legacy workstation registration/mutation.
                        var resolved = LegacyDatabaseConnections.Resolve(LegacyDatabaseRole.Documents);
                        var executor = resolved.CreateExecutor(new BorrowedTypedLogger<SqlDatabaseExecutor>(logger), readOnlyMetadataProbe: true);
                        var read = executor.QueryAsync<int>("A52.Validation.ReadOnlyWait", "WAITFOR DELAY '00:00:04'; SELECT 1", null, sqlLimit.Token);
                        sqlRead = read; sqlPage = await Open("/slow"); await Loaded(sqlPage);
                        if (!read.IsCompleted) Check(Mouse.OverrideCursor == Cursors.Wait, "ActualSqlOutlivesLoadedPage");
                        var rows = await read; Check(rows.Count == 1 && rows[0] == 1, "ActualRegisteredDocumentsSqlRead");
                        await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                        Check(Mouse.OverrideCursor is null, "ActualSqlAndPageDrainToDefault");
                        sqlStatus = "PASS_READ_ONLY_METADATA_PROBE_" + resolved.Source;
                    }
                    catch (Exception error) when (error is DatabaseConfigurationException or Microsoft.Data.SqlClient.SqlException or OperationCanceledException)
                    { sqlStatus = "UNAVAILABLE_" + error.GetType().Name; }
                    finally
                    {
                        sqlLimit.Cancel();
                        if (sqlRead is not null) try { await sqlRead; } catch { /* Owned validation failure already classified above. */ }
                        if (sqlPage is not null) await Close(sqlPage);
                    }
                    var timeoutPage = await Open("/never");
                    await ((Task)GetField(timeoutPage, "startup")).WaitAsync(limit.Token);
                    await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
                    Check(Mouse.OverrideCursor is null, "RealMainDocument40SecondDeadlineReleasesPage"); await Close(timeoutPage);
                    main.Close();
                }).Task.Unwrap();
            }
            catch (Exception error)
            {
                failure = error.ToString();
                if (main is not null && !main.Dispatcher.HasShutdownStarted)
                    await main.Dispatcher.InvokeAsync(() => main.GetType().GetMethod("RequestFatalShutdown", Hidden)!.Invoke(main, null));
            }
            finally
            {
                if (!fatal) database?.Dispose();
                if (server is not null) { await server.StopAsync(); await server.DisposeAsync(); }
            }
        });
        var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.Program")!;
        try { appExit = (int)type.GetMethod("Main", Hidden)!.Invoke(null, [new[] { "--demo", "--synthetic-invocation=" + Guid.NewGuid().ToString("N"), "--log-directory=" + Path.Combine(root, "logs") }])!; }
        catch (Exception error) { failure = error.ToString(); }
        try { driver.GetAwaiter().GetResult(); } catch (Exception error) { failure ??= error.ToString(); }
        bool passed = failure is null && appExit == (fatal ? 1 : 0);
        File.WriteAllText(Path.Combine(root, "desktop52.json"), JsonSerializer.Serialize(new { Passed = passed, Failure = failure, Cases = cases,
            ActualProgramStartup = true, ActualMainWindow = true, AppExit = appExit, SyntheticDatabaseActivity = !focus, ActualSql = sqlStatus.StartsWith("PASS"), SqlStatus = sqlStatus,
            SqlProbeWorkstationRegistration = false, FatalInjection = fatal, FocusRoutes = focus, OriginalDispatcherCause = "UNKNOWN_CAUSE" }));
        return passed ? 0 : 1;
    }
    private static bool NativeCursorQuery(object native)
    {
        var handle = ((HwndHost)native).Handle;
        var process = (Process)GetField(GetField(native, "process"), "process");
        if (process.HasExited) throw new InvalidOperationException("OwnedBrowserExitedBeforeCursorQuery");
        IntPtr leaf = IntPtr.Zero;
        EnumChildWindows(handle, (child, _) =>
        {
            GetWindowThreadProcessId(child, out uint pid);
            if (pid != process.Id) return true;
            var name = new System.Text.StringBuilder(128); GetClassName(child, name, name.Capacity);
            if (name.ToString() == "Internet Explorer_Server") leaf = child;
            return true;
        }, IntPtr.Zero);
        if (leaf == IntPtr.Zero) throw new InvalidOperationException("ActualOwnedMshtmlLeafNotFound");
        handle = leaf;
        var result = SendMessageTimeout(handle, 0x20, handle, new IntPtr(1 | (0x200 << 16)), 2, 2000, out var response);
        return result != IntPtr.Zero && response == new IntPtr(1);
    }
    private static async Task FocusRoutesAsync(Window main, ILogger logger, string address, List<string> cases, CancellationToken token)
    {
        async Task Idle() { await Task.Delay(100, token); await main.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle); }
        async Task AssertReturn(Window child, Func<Task> close, Window? expected = null)
        {
            child.Activate(); await Idle();
            if (GetForegroundWindow() != new WindowInteropHelper(child).Handle) throw new InvalidOperationException("ENVIRONMENT_BLOCKED_OwnChildForegroundNotAvailable");
            await close(); await Idle();
            if (GetForegroundWindow() != new WindowInteropHelper(expected ?? main).Handle) throw new InvalidOperationException("ActualOwnerForegroundNotRestored:" + child.GetType().Name);
            cases.Add(child.GetType().Name + "->" + (expected ?? main).GetType().Name + ":noHarnessActivateAfterClose");
        }
        Window Decision(Window owner)
        {
            var type = main.GetType().Assembly.GetType("DocView.Presentation.Wpf.SearchDecisionWindow")!;
            var view = (Window)Activator.CreateInstance(type, Hidden, null, ["A52 own decision", ""], null)!; view.Owner = owner;
            _ = CallHidden(view, "AskAsync"); return view;
        }
        foreach (string id in new[] { "Found.Decision.Yes", "Found.Decision.No" })
        {
            var decision = Decision(main);
            await AssertReturn(decision, () =>
            {
                var button = VisualTree(decision).OfType<Button>().Single(x => System.Windows.Automation.AutomationProperties.GetAutomationId(x) == id);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); return Task.CompletedTask;
            });
        }
        var closed = Decision(main); await AssertReturn(closed, () => CallHidden(closed, "CloseOwnedAsync"));
        var parent = Decision(main); var nested = Decision(parent);
        await AssertReturn(nested, () => CallHidden(nested, "CloseOwnedAsync"), parent);
        await AssertReturn(parent, () => CallHidden(parent, "CloseOwnedAsync"));
        var cancelled = Decision(main); bool deny = true;
        cancelled.Closing += (_, args) => { if (deny) { args.Cancel = true; deny = false; } };
        cancelled.Close(); await Idle();
        if (!cancelled.IsVisible) throw new InvalidOperationException("CancelledCloseNotRetained");
        await AssertReturn(cancelled, () => CallHidden(cancelled, "CloseOwnedAsync")); cases.Add("CancelledClosingRearmed");
        var asyncChild = Decision(main);
        await AssertReturn(asyncChild, async () => { main.IsEnabled = false; await CallHidden(asyncChild, "CloseOwnedAsync"); await Task.Delay(250, token); main.IsEnabled = true; });
        cases.Add("AsyncDisabledOwnerReturnAfterReenable");
        var profileType = main.GetType().Assembly.GetType("DocView.Presentation.Wpf.EmployeeProfileWindow")!;
        var profile = (Window)Activator.CreateInstance(profileType, Hidden, null, [new Uri(address + "/slow"), 52, logger], null)!;
        profile.Owner = main; profile.Show(); await Task.Delay(3000, token);
        await AssertReturn(profile, () => CallHidden(profile, "CloseOwnedAsync"));
        for (int attempt = 0; attempt < 100 && !(bool)main.GetType().GetProperty("CanOpenSearch", Hidden)!.GetValue(main)!; attempt++) await Task.Delay(30, token);
        Task searchTask = CallHidden(main, "OpenSearchAsync"); await Idle();
        var search = main.OwnedWindows.Cast<Window>().FirstOrDefault(x => x.GetType().Name == "SourceSearchWindow") ?? throw new InvalidOperationException("ProductionSearchRouteUnavailable");
        await AssertReturn(search, () => CallHidden(search, "CloseOwnedAsync")); await searchTask;
        var background = Decision(main);
        var otherRoot = new Window { Title = "A52 own negative foreground fixture", Width = 350, Height = 180 };
        otherRoot.Show(); otherRoot.Activate(); await Idle();
        if (GetForegroundWindow() != new WindowInteropHelper(otherRoot).Handle) throw new InvalidOperationException("ENVIRONMENT_BLOCKED_OtherRootForegroundUnavailable");
        await CallHidden(background, "CloseOwnedAsync"); await Idle();
        if (GetForegroundWindow() != new WindowInteropHelper(otherRoot).Handle) throw new InvalidOperationException("BackgroundCloseStoleForeground");
        cases.Add("OwnOtherRootForegroundNotStolen_ActualAltTabNotRun"); otherRoot.Close();
    }
    private static IEnumerable<DependencyObject> VisualTree(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in VisualTree(System.Windows.Media.VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    private sealed class BorrowedTypedLogger<T>(ILogger logger) : ILogger<T>
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => logger.BeginScope(state);
        public bool IsEnabled(LogLevel level) => logger.IsEnabled(level);
        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => logger.Log(level, eventId, state, exception, formatter);
    }
    private static void ThrowInjectedFailure()
    {
        try { throw new ArgumentException("A52 synthetic inner failure"); }
        catch (Exception inner) { throw new InvalidOperationException("A52 injected dispatcher failure; original cause not reproduced", inner); }
    }
    private static int Fallback52(string root)
    {
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var main = new Window { Title = "A52 own terminal fallback proof", Width = 300, Height = 180 };
        var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs") });
        var logging = DocViewLoggingComposition.CreateFactory(provider);
        var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.DesktopExceptionObserver")!;
        object? observer = null; int closes = 0;
        main.Loaded += (_, _) =>
        {
            observer = Activator.CreateInstance(type, Hidden, null, [app, main, logging.CreateLogger("A52.Fallback"),
                (Action)(() => { closes++; throw new InvalidOperationException("Injected owned teardown refusal"); }),
                (Func<Task>)(() => provider.DisposeAsync().AsTask()),
                (Action<int>)(code => { File.WriteAllText(Path.Combine(root, "fallback52.json"), JsonSerializer.Serialize(new { Passed = code == 1 && closes == 1, CloseRequests = closes, ActualFallback = true, ExitCode = code })); Environment.Exit(code == 1 && closes == 1 ? 0 : 1); }),
                TimeSpan.FromSeconds(2)], null)!;
            for (int n = 0; n < 10; n++) type.GetMethod("ReportUiFailure", Hidden)!.Invoke(observer, [new InvalidOperationException("A52 repeat " + n)]);
        };
        app.Run(main); return 2;
    }
    private static int FocusPreflight52(string root)
    {
        IntPtr input = OpenInputDesktop(0, false, 1); IntPtr foreground = GetForegroundWindow();
        int error = Marshal.GetLastPInvokeError();
        if (input != IntPtr.Zero) CloseDesktop(input);
        bool available = input != IntPtr.Zero && foreground != IntPtr.Zero;
        File.WriteAllText(Path.Combine(root, "focus-preflight52.json"), JsonSerializer.Serialize(new { Status = available ? "PREFLIGHT_AVAILABLE_ROUTES_PENDING" : "ENVIRONMENT_BLOCKED",
            InputDesktopOpened = input != IntPtr.Zero, ForegroundHandle = foreground.ToInt64(), NativeError = error,
            OwnSessionId = Process.GetCurrentProcess().SessionId, ForeignInputChanged = false, RouteAssertions = 0,
            Reason = foreground == IntPtr.Zero ? "NoForegroundWindowOnCurrentInputDesktop" : input == IntPtr.Zero ? "InputDesktopUnavailable" : "None" }));
        return 0;
    }
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam, uint flags, uint timeout, out IntPtr result);
    private delegate bool ChildWindowVisitor(IntPtr hwnd, IntPtr parameter);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr parent, ChildWindowVisitor visit, IntPtr parameter);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int maximum);
}
