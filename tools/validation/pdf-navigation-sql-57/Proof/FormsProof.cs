using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Controls;
using System.Windows.Interop;
using DocView.Browser.Wpf;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    private static async Task FormsProof(bool desktopInput)
    {
        Stage = "Native electronic forms";
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(Root, "logs") });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        var logger = factory.CreateLogger("B57.Forms");
        var marks = new ConcurrentDictionary<string, int>();
        var requests = new ConcurrentQueue<object>();
        var slowRequested = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var slowResponse = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var builder = WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.AddSignalR(o => { o.KeepAliveInterval = TimeSpan.FromSeconds(2); o.ClientTimeoutInterval = TimeSpan.FromSeconds(15); });
        await using var server = builder.Build();
        server.MapHub<FormsHub57>("/hub");
        server.MapGet("/slow", async context =>
        {
            slowRequested.TrySetResult();
            await slowResponse.Task.WaitAsync(context.RequestAborted);
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("<html><body>Controlled main load</body></html>");
        });
        server.MapGet("/mark/{name}", (string name) => { marks.AddOrUpdate(name, 1, (_, n) => n + 1); return "ok"; });
        server.MapPost("/submit", context => { marks.AddOrUpdate("submit", 1, (_, n) => n + 1); return context.Response.WriteAsync("<html><body>Submitted</body></html>"); });
        server.MapGet("/linked", context => { marks.AddOrUpdate("link", 1, (_, n) => n + 1); return context.Response.WriteAsync("<html><body>Followed</body></html>"); });
        server.MapGet("/popup", context => { marks.AddOrUpdate("popup", 1, (_, n) => n + 1); return context.Response.WriteAsync("<html><script>if(window.opener){(new Image()).src='/mark/opener';}setTimeout(function(){window.close();},800);</script><body>Owned popup</body></html>"); });
        server.MapGet("/form", context =>
        {
            requests.Enqueue(new { Query = context.Request.QueryString.Value, Transport = context.Request.Query["transport"].ToString() });
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync(FormHtml57.Replace("TRANSPORT", context.Request.Query["transport"] == "poll" ? "poll" : context.Request.Query["transport"] == "ws" ? "ws" : "none"));
        });
        server.MapGet("/error", () => Microsoft.AspNetCore.Http.Results.Content("<html><script>throw new Error('B57SyntheticScriptFailure');</script><body>error</body></html>", "text/html"));
        server.MapGet("/close", () => Microsoft.AspNetCore.Http.Results.Content("<html><script>setTimeout(function(){window.close();},500);</script><body>close attempt</body></html>", "text/html"));
        await server.StartAsync(Token);
        using var heartbeatLifetime = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var heartbeatTask = Heartbeats();
        string origin = server.Urls.Single();
        var allowed = new HashSet<string>(StringComparer.Ordinal) { origin };
        var web = new ContentControl(); var otherPanel = new ContentControl { Content = "Other panel", Width = 80 };
        var panels = new DockPanel(); DockPanel.SetDock(otherPanel, Dock.Right); panels.Children.Add(otherPanel); panels.Children.Add(web);
        Window.Width = 620; Window.Height = 470; Window.Content = panels; await Layout();
        var waits = Wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
        using var registeredPanel = (IDisposable)waits.GetMethod("RegisterPanel", Hidden | BindingFlags.Static)!.Invoke(null, [web, "Browser"])!;
        using var otherRegistration = (IDisposable)waits.GetMethod("RegisterPanel", Hidden | BindingFlags.Static)!.Invoke(null, [otherPanel, "List"])!;
        Guid otherIdentity = (Guid)otherRegistration.GetType().GetProperty("Identity", Hidden)!.GetValue(otherRegistration)!;
        var type = Wpf.GetType("DocView.Presentation.Wpf.ElectronicFormDisplay")!;
        var display = (IElectronicFormDisplay)Activator.CreateInstance(type, Hidden, null,
            [web, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"), allowed, logger,
             BrowserCompatibilityConfiguration.Parse(null, allowed)], null)!;
        bool oldRestriction = DocView.Browser.Contracts.BrowserOrigins.EnforceNavigationOrigins;
        Results.Add(new { Case = "OriginPolicyIdentity", Enforced = oldRestriction, Changed = false });
        try
        {
            var pendingMainLoad = display.ShowDocumentAsync(new Uri(origin + "/slow"), Token);
            try
            {
                await slowRequested.Task.WaitAsync(TimeSpan.FromSeconds(15), Token); await Layout();
                Check(web.Cursor == System.Windows.Input.Cursors.Wait && otherPanel.Cursor != System.Windows.Input.Cursors.Wait,
                    "NativeMainLoadWaitIsPanelLocal58");
            }
            finally { slowResponse.TrySetResult(); }
            await pendingMainLoad; await Layout();
            Check(web.Cursor != System.Windows.Input.Cursors.Wait, "NativeMainLoadWaitReleased58");
            await display.ClearAsync(Token);
            foreach (bool main in new[] { true, false })
            foreach (string template in new[] { origin + "/form", origin + "/form?marker=A%2BB+text", origin + "/form#section", origin + "/form?marker=A%2BB+text#section" })
            {
                var address = new ElectronicFormNavigationPolicy().Resolve(new(new(42, 7, true, true, template), Guid.NewGuid(), main, true, null, allowed));
                int before = requests.Count;
                await display.ShowDocumentAsync(address, Token); await Layout();
                await Until(() => requests.Count > before);
                Check(requests.Last().GetType().GetProperty("Query")!.GetValue(requests.Last())?.ToString() == address.Query, "NativeGet58:" + main + ":Fragment=" + (address.Fragment.Length > 0));
                Check(web.Cursor != System.Windows.Input.Cursors.Wait, "BrowserPanelIdleAfterMainLoaded58");
                Results.Add(new { Case = "Url58", Main = main, Uri = address.AbsoluteUri, ActualGetQuery = address.Query, FragmentSentToServer = false });
                await display.ClearAsync(Token);
            }
            foreach (bool main in new[] { true, false })
            {
                var subscription = Guid.NewGuid();
                string template = origin + "/form?transport=none&marker=A%2BB+text&id=";
                var address = new ElectronicFormNavigationPolicy().Resolve(new(new(42, 7, true, true, template), subscription, main, true, null, allowed));
                await display.ShowDocumentAsync(address, Token); await Layout();
                await Until(() => marks.ContainsKey("ready"));
                Check(requests.Last().GetType().GetProperty("Query")!.GetValue(requests.Last())?.ToString() == address.Query, "InitialGetParity:" + main);
                var browser = (NativeBrowserView)web.Content;
                await NativeAction(browser, 50, 30, false, desktopInput, "ButtonMouse");
                await Until(() => marks.GetValueOrDefault("click") > (main ? 0 : 2));
                await NativeAction(browser, 50, 30, true, desktopInput, "ButtonKeyboard");
                await Until(() => marks.GetValueOrDefault("click") >= (main ? 2 : 4));
                Check(web.IsVisible && web.Content == browser, "FormVisibleAfterInput:" + main);
                await NativeAction(browser, 290, 30, false, desktopInput, "NativePopupMouse");
                await Until(() => marks.GetValueOrDefault("popup") >= (main ? 1 : 2));
                await Until(() => marks.GetValueOrDefault("opener") >= (main ? 1 : 2));
                await Task.Delay(1000, Token);
                Check(!browser.WaitForExitAsync(Token).IsCompleted, "NativePopupOpenerRetainsMainView:" + main);
                await NativeAction(browser, 40, 91, false, desktopInput, "LinkMouse");
                await Until(() => marks.GetValueOrDefault("link") >= (main ? 1 : 2));
                Check(!browser.WaitForExitAsync(Token).IsCompleted, "LinkRetainsOwnedBrowser:" + main);
                await display.ShowDocumentAsync(address, Token); browser = (NativeBrowserView)web.Content;
                await NativeAction(browser, 50, 182, false, desktopInput, "NativeFormSubmitMouse");
                await Until(() => marks.GetValueOrDefault("submit") >= (main ? 1 : 2));
                Check(!browser.WaitForExitAsync(Token).IsCompleted, "PostbackRetainsOwnedBrowser:" + main);
                await display.ClearAsync(Token);
            }
            foreach (string transport in new[] { "ws", "poll" })
            {
                Stage = "SignalR fixture " + transport; int connections = FormsHub57.Connections;
                await display.ShowDocumentAsync(new(origin + "/form?transport=" + transport), Token);
                using (var unrelatedRoute = DocView.Application.DatabaseActivity.RoutePanel(otherIdentity))
                using (var unrelatedSql = await DocView.Application.DatabaseActivity.EnterAsync())
                    Check(web.Cursor != System.Windows.Input.Cursors.Wait && otherPanel.Cursor == System.Windows.Input.Cursors.Wait,
                        "OtherRegisteredPanelWaitDoesNotWaitBrowser58:" + transport);
                var browser = (NativeBrowserView)web.Content;
                await Until(() => FormsHub57.Connections > connections);
                await NativeAction(browser, 50, 30, false, desktopInput, "SignalRButton:" + transport);
                int beats = marks.GetValueOrDefault("beat");
                await Until(() => marks.GetValueOrDefault("beat") >= beats + 2);
                connections = FormsHub57.Connections; FormsHub57.Disconnect();
                await Until(() => FormsHub57.Connections > connections);
                beats = marks.GetValueOrDefault("beat"); await Until(() => marks.GetValueOrDefault("beat") >= beats + 2);
                Check(web.IsVisible && web.Content == browser && !browser.WaitForExitAsync(Token).IsCompleted, "SignalRConnectHeartbeatReconnectRetainsView:" + transport);
                await display.ClearAsync(Token);
            }
            Stage = "Form diagnostics";
            await display.ShowDocumentAsync(new(origin + "/close"), Token); var closeBrowser = (NativeBrowserView)web.Content;
            await Task.Delay(1200, Token); Check(!closeBrowser.WaitForExitAsync(Token).IsCompleted, "ScriptCloseDoesNotDestroyDesktopView");
            await display.ClearAsync(Token);
            await display.ShowDocumentAsync(new(origin + "/error"), Token); await Task.Delay(500, Token); await display.ClearAsync(Token);
            bool refused = false;
            try { await display.ShowDocumentAsync(new(origin + "/missing"), Token); } catch (BrowserProcessException) { refused = true; }
            Check(refused, "Http404Distinguished");
        }
        finally
        {
            heartbeatLifetime.Cancel(); await heartbeatTask;
            await display.ClearAsync(CancellationToken.None); Window.Content = null; await server.StopAsync();
        }
        await sink.DisposeAsync();
        var lines = Directory.GetFiles(Path.Combine(Root, "logs"), "*.jsonl", SearchOption.AllDirectories).SelectMany(File.ReadAllLines);
        var observed = new List<string>();
        var iconReceipts = new List<string>();
        foreach (string line in lines)
        {
            using var json = JsonDocument.Parse(line);
            var properties = json.RootElement.GetProperty("Properties");
            if (properties.TryGetProperty("BrowserEvent", out var name))
            {
                observed.Add(name.GetString() ?? "");
                if (name.GetString() is "WindowIcon" or "PopupIcon" && properties.TryGetProperty("BrowserReason", out var reason))
                    iconReceipts.Add(name.GetString() + ":" + reason.GetString());
            }
        }
        Check(observed.Contains("NativeInput") && observed.Contains("DocumentInput"), "ActualNativeInputReceiptInJsonl");
        Check(observed.Contains("ScriptError") && observed.Contains("NavigationError"), "ActualNativeScriptAndNavigationErrorInJsonl");
        Check(observed.Contains("Dispose") && observed.Contains("ProcessExit"), "ActualRequestedCloseAndExitInJsonl");
        Check(iconReceipts.Any(x => x == "WindowIcon:OriginalArchiveIco;Small=True;Big=True"), "NativeOwnerArchiveIcon58");
        Check(iconReceipts.Any(x => x == "PopupIcon:OriginalArchiveIco;Small=True;Big=True"), "NativePopupArchiveIcon58");
        Results.Add(new { Case = "ElectronicFormEvidence", Engine = "Legacy MSHTML", ActualEmbeddedWpf = true,
            Transport = "ASP.NET Core SignalR JSON WebSocket and long polling fixture; production legacy version UNKNOWN; SSE unavailable in MSHTML",
            RealDomain = "REAL_NOT_VERIFIED", Marks = marks, InitialGetRequests = requests, NativeEvents = observed.Distinct().ToArray() });
        async Task Heartbeats()
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
            try
            {
                while (await timer.WaitForNextTickAsync(heartbeatLifetime.Token))
                    await server.Services.GetRequiredService<IHubContext<FormsHub57>>().Clients.All.SendAsync("heartbeat", "fixture", heartbeatLifetime.Token);
            }
            catch (OperationCanceledException) when (heartbeatLifetime.IsCancellationRequested) { }
        }
    }

    private const string FormHtml57 = """
        <!DOCTYPE html><html><head><meta http-equiv="X-UA-Compatible" content="IE=edge"><style>
        body{margin:0}button{position:absolute;left:8px;top:8px;width:200px;height:44px}a{position:absolute;left:8px;top:80px;height:25px}
        </style></head><body><button id="action" onclick="mark('click')">Fixture action</button><button style="left:230px" onclick="window.open('/popup','fixture','width=400,height=240')">Popup</button><a href="/linked">Fixture link</a>
        <form action="/submit" method="post"><input style="position:absolute;top:140px" name="v" value="fixture"><input style="position:absolute;top:170px" type="submit" value="Submit"></form>
        <script>
        function mark(n){var i=new Image();i.src='/mark/'+n+'?t='+new Date().getTime();}
        function ws(){var s=new WebSocket('ws://'+location.host+'/hub');s.onopen=function(){s.send('{"protocol":"json","version":1}\u001e');};s.onmessage=function(){mark('beat');};s.onclose=function(){setTimeout(ws,200);};window.transport=s;}
        function request(method,url,body,done){var x=new XMLHttpRequest();x.open(method,url,true);x.onreadystatechange=function(){if(x.readyState==4)done(x);};if(method=='POST')x.setRequestHeader('Content-Type','text/plain;charset=UTF-8');x.send(body);}
        function poll(){request('POST','/hub/negotiate?negotiateVersion=1',null,function(n){if(n.status!=200){setTimeout(poll,300);return;}var id=JSON.parse(n.responseText).connectionToken;
          function next(){request('GET','/hub?id='+encodeURIComponent(id),null,function(r){if(r.status==200){if(r.responseText)mark('beat');setTimeout(next,30);}else setTimeout(poll,300);});}
          request('GET','/hub?id='+encodeURIComponent(id),null,function(r){if(r.status!=200){setTimeout(poll,300);return;}request('POST','/hub?id='+encodeURIComponent(id),'{"protocol":"json","version":1}\u001e',function(){});next();});});}
        mark('ready');var kind='TRANSPORT';if(kind=='ws')setTimeout(ws,300);if(kind=='poll')setTimeout(poll,300);
        </script></body></html>
        """;

    private static async Task NativeAction(NativeBrowserView browser, int x, int y, bool keyboard, bool desktop, string label)
    {
        Stage = "Native input " + label;
        var process = (OwnedBrowserProcess)typeof(NativeBrowserView).GetField("process", Hidden)!.GetValue(browser)!;
        var owned = (Process)typeof(OwnedBrowserProcess).GetField("process", Hidden)!.GetValue(process)!;
        IntPtr server = IntPtr.Zero;
        EnumChildWindows(browser.Handle, (child, _) => {
            var name = new System.Text.StringBuilder(128); GetClassName(child, name, name.Capacity);
            GetWindowThreadProcessId(child, out uint pid);
            if (pid == owned.Id && name.ToString() == "Internet Explorer_Server") server = child;
            return true;
        }, IntPtr.Zero);
        if (server == IntPtr.Zero) throw new InvalidOperationException("Owned MSHTML input HWND unavailable");
        await process.FocusAsync(Token);
        bool physical = false;
        if (desktop)
        {
            IntPtr window = new WindowInteropHelper(Window).Handle;
            SetForegroundWindow(window); await Task.Delay(50, Token);
            var point = new Point57(x, y); ClientToScreen(server, ref point);
            if (GetForegroundWindow() == window && GetWindowThreadProcessId(WindowFromPoint(point), out uint hitPid) != 0 && hitPid == owned.Id)
            {
                if (keyboard)
                {
                    var down = new Input57 { Type = 1, Keyboard = new() { VirtualKey = 0x20 } };
                    var up = down; up.Keyboard.Flags = 2;
                    physical = SendInput(2, [down, up], Marshal.SizeOf<Input57>()) == 2;
                }
                else
                {
                    SetCursorPos(point.X, point.Y);
                    physical = SendInput(2, [new() { Mouse = new() { Flags = 2 } }, new() { Mouse = new() { Flags = 4 } }], Marshal.SizeOf<Input57>()) == 2;
                }
            }
        }
        if (!physical)
        {
            // Actual native hit-test/DOM input path, explicitly distinct from hardware input.
            // No DOM .click, JS execution bridge, arbitrary foreign HWND or global focus is used here.
            if (keyboard)
            {
                await PostOwned(server, 0x100, new(0x20), new(1)); await PostOwned(server, 0x102, new(0x20), new(1));
                await PostOwned(server, 0x101, new(0x20), new(unchecked((int)0xc0000001)));
            }
            else
            {
                var point = new IntPtr((y << 16) | x); await PostOwned(server, 0x200, IntPtr.Zero, point);
                await PostOwned(server, 0x201, new(1), point); await PostOwned(server, 0x202, IntPtr.Zero, point);
            }
        }
        Results.Add(new { Case = label, Input = physical ? "Windows SendInput with verified owned foreground/hit HWND" : "Owned native posted mouse/keyboard messages; not hardware", HostPid = owned.Id });
        static Task PostOwned(IntPtr hwnd, uint message, IntPtr w, IntPtr l) => Task.Run(() => {
            if (SendMessageTimeout(hwnd, message, w, l, 2, 2000, out _) == IntPtr.Zero) throw new InvalidOperationException("Owned native input timeout");
        });
    }
    [StructLayout(LayoutKind.Sequential)] private struct Point57(int x, int y) { internal int X = x, Y = y; }
    [StructLayout(LayoutKind.Explicit, Size = 40)] private struct Input57
    { [FieldOffset(0)] internal uint Type; [FieldOffset(8)] internal Mouse57 Mouse; [FieldOffset(8)] internal Keyboard57 Keyboard; }
    [StructLayout(LayoutKind.Sequential)] private struct Mouse57 { internal int X, Y; internal uint Data, Flags, Time; internal UIntPtr Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct Keyboard57 { internal ushort VirtualKey, Scan; internal uint Flags, Time; internal UIntPtr Extra; }
    private delegate bool Child57(IntPtr hwnd, IntPtr argument);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(IntPtr root, Child57 callback, IntPtr argument);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr hwnd, System.Text.StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref Point57 point);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Point57 point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input57[] input, int size);
    [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint message, IntPtr w, IntPtr l, uint flags, uint timeout, out UIntPtr result);
}

public sealed class FormsHub57 : Hub
{
    internal static int Connections;
    private static readonly ConcurrentDictionary<string, HubCallerContext> Contexts = new();
    public override Task OnConnectedAsync() { Interlocked.Increment(ref Connections); Contexts[Context.ConnectionId] = Context; return base.OnConnectedAsync(); }
    public override Task OnDisconnectedAsync(Exception? exception) { Contexts.TryRemove(Context.ConnectionId, out _); return base.OnDisconnectedAsync(exception); }
    internal static void Disconnect() { foreach (var context in Contexts.Values) context.Abort(); }
}
