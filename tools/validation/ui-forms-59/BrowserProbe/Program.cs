using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DocView.Browser.Wpf;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

internal static class Program
{
    private static readonly BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    [STAThread]
    private static int Main(string[] args)
    {
        string root = Path.GetFullPath(args.Single()); Directory.CreateDirectory(root);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(75));
        var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Width = 800, Height = 600, Title = "B59 owned browser probe" };
        int exit = 1;
        window.Loaded += async (_, _) =>
        {
            try { await Run(window, root, deadline.Token); exit = 0; }
            catch (Exception error) { File.WriteAllText(Path.Combine(root, "failure.txt"), error.ToString()); }
            finally { window.Close(); app.Shutdown(exit); }
        };
        app.Run(window); return exit;
    }

    private static async Task Run(Window window, string root, CancellationToken token)
    {
        var records = new ConcurrentQueue<object>();
        int streams = 0, ticks = 0, clicks = 0, posts = 0, externalLaunches = 0, unintendedExternalNavigation = 0;
        var builder = WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders(); builder.WebHost.UseUrls("http://127.0.0.1:0");
        await using var server = builder.Build();
        server.MapGet("/tick", (HttpContext c) => { Interlocked.Increment(ref ticks); return "ok"; });
        server.MapGet("/click", () => { Interlocked.Increment(ref clicks); return "ok"; });
        server.MapPost("/posted", () => { Interlocked.Increment(ref posts); return Results.Content("<html><body>Postback completed inside the form</body></html>","text/html"); });
        server.MapGet("/external/{kind}", () => { Interlocked.Increment(ref unintendedExternalNavigation); return "Unexpected embedded navigation"; });
        server.MapGet("/form", () => Results.Content("""
            <html><head><meta http-equiv="X-UA-Compatible" content="IE=edge"></head><body>
            <button style="width:200px;height:60px" onclick="(new Image()).src='/click?x='+new Date().getTime()">Live form action</button>
            <a style="position:absolute;left:10px;top:100px;width:300px;height:35px" href="/external/same">Same window link</a>
            <a style="position:absolute;left:10px;top:145px;width:300px;height:35px" href="/external/blank" target="_blank">New window link</a>
            <a style="position:absolute;left:10px;top:190px;width:300px;height:35px" href="/external/script" onclick="window.open(this.href);return false">Script user link</a>
            <a style="position:absolute;left:10px;top:235px;width:300px;height:35px" href="#inside">Local fragment</a>
            <span id="inside">Fragment target</span>
            <form method="post" action="/posted"><input type="hidden" name="synthetic" value="1"><button type="submit" style="position:absolute;left:10px;top:285px;width:250px;height:40px">Submit ordinary form</button></form>
            <script>
            window.streamMessages=0;
            window.receive=function(id){window.streamMessages++;(new Image()).src='/tick?id='+id+'&x='+new Date().getTime();};
            window.reconnect=function(){var f=document.createElement('iframe');f.style.display='none';document.body.appendChild(f);
              setTimeout(function(){f.src='/signalr/connect?transport=foreverFrame&clientProtocol=2.1&frameId='+new Date().getTime();},30);};
            setTimeout(reconnect,500);
            </script></body></html>
            """, "text/html"));
        server.MapGet("/signalr/connect", async context =>
        {
            int request = Interlocked.Increment(ref streams);
            records.Enqueue(new { Case = "ForeverFrameRequest", Transport = context.Request.Query["transport"].ToString(), Protocol = context.Request.Query["clientProtocol"].ToString(), request });
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("<html><body>" + new string(' ', 4096), context.RequestAborted); await context.Response.Body.FlushAsync(context.RequestAborted);
            for (int i = 0; i < 6; i++)
            {
                await context.Response.WriteAsync("<script>parent.receive(" + (request * 100 + i) + ");</script>" + new string(' ', 1024), context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted); await Task.Delay(250, context.RequestAborted);
            }
            if (request == 1) await context.Response.WriteAsync("<script>parent.reconnect();</script>", context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
            // Reconnect releases the previous transport instead of occupying every per-origin HTTP connection.
            if (request == 1) return;
            await Task.Delay(TimeSpan.FromSeconds(20), context.RequestAborted);
        });
        await server.StartAsync(token);
        await using var sink = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs") });
        using var factory = DocViewLoggingComposition.CreateFactory(sink);
        var log = factory.CreateLogger("B59.BrowserProbe");
        var surface = new ContentControl(); window.Content = surface;
        var wpf = Assembly.Load("DocView.Presentation.Wpf");
        var waits = wpf.GetType("DocView.Presentation.Wpf.DatabaseWaitCursor", true)!;
        using var registration = (IDisposable)waits.GetMethod("RegisterPanel", Hidden | BindingFlags.Static)!.Invoke(null, [surface, "Browser"])!;
        string origin = server.Urls.Single(); var origins = new HashSet<string>(StringComparer.Ordinal) { origin };
        var display = (IElectronicFormDisplay)Activator.CreateInstance(wpf.GetType("DocView.Presentation.Wpf.ElectronicFormDisplay", true)!, Hidden, null,
            [surface, Path.Combine(AppContext.BaseDirectory, "BrowserHost", "DocView.Browser.Host.exe"), origins, log, BrowserCompatibilityConfiguration.Parse(null, origins)], null)!;
        bool frameIdentityPass = false;
        try
        {
            await display.ShowDocumentAsync(new Uri(origin + "/form"), token);
            var browser = (NativeBrowserView)surface.Content;
            browser.ExternalLinkLauncher = uri => { records.Enqueue(new { Case = "TestExternalLauncher", Path = uri.AbsolutePath }); Interlocked.Increment(ref externalLaunches); };
            await Task.Delay(5000, token);
            bool alive = !browser.WaitForExitAsync(token).IsCompleted;
            bool idle = surface.Cursor != System.Windows.Input.Cursors.Wait;
            records.Enqueue(new { Case = "AfterStreamingAndReconnect", Alive = alive, BrowserIdle = idle, Streams = streams, Messages = ticks });
            if (!alive) throw new InvalidOperationException("Native host exited during foreverFrame scenario.");
            if (streams < 2 || ticks < 8) throw new InvalidOperationException("Streaming iframe/reconnect did not deliver expected script messages.");
            if (!idle) throw new InvalidOperationException("Streaming connection held the browser wait cursor.");
            var process = (OwnedBrowserProcess)typeof(NativeBrowserView).GetField("process", Hidden)!.GetValue(browser)!;
            var owned = (Process)typeof(OwnedBrowserProcess).GetField("process", Hidden)!.GetValue(process)!;
            nint input = 0;
            EnumChildWindows(browser.Handle, (child, _) =>
            {
                var name = new System.Text.StringBuilder(128); GetClassName(child, name, name.Capacity);
                GetWindowThreadProcessId(child, out uint pid);
                if (input == 0 && pid == owned.Id && name.ToString() == "Internet Explorer_Server") input = child;
                return true;
            }, 0);
            if (input == 0) throw new InvalidOperationException("Owned native input target missing.");
            await process.FocusAsync(token);
            PostMessageW(input, 0x201, 1, (25 << 16) | 40); PostMessageW(input, 0x202, 0, (25 << 16) | 40);
            for (int i = 0; i < 30 && clicks == 0; i++) await Task.Delay(100, token);
            records.Enqueue(new { Case = "ButtonDuringStreaming", Input = "Owned posted native messages, not hardware", Clicks = clicks });
            if (clicks != 1) throw new InvalidOperationException("Form action did not execute while foreverFrame remained connected.");
            for (int link = 0; link < 3; link++)
            {
                int y = 110 + link * 45;
                PostMessageW(input, 0x201, 1, (y << 16) | 40); PostMessageW(input, 0x202, 0, (y << 16) | 40);
                for (int i = 0; i < 25 && externalLaunches < link + 1; i++) await Task.Delay(100, token);
                if (externalLaunches != link + 1) throw new InvalidOperationException("Link was not dispatched exactly once: " + link + "; launches=" + externalLaunches);
            }
            PostMessageW(input, 0x201, 1, (245 << 16) | 40); PostMessageW(input, 0x202, 0, (245 << 16) | 40);
            await Task.Delay(250, token);
            PostMessageW(input, 0x201, 1, (25 << 16) | 40); PostMessageW(input, 0x202, 0, (25 << 16) | 40);
            for (int i = 0; i < 25 && clicks < 2; i++) await Task.Delay(100, token);
            // First focus the ordinary anchor through its actual native click; Tab translation
            // is not simulated by directly posting WM_KEYDOWN to an ActiveX child.
            PostMessageW(input, 0x201, 1, (110 << 16) | 40); PostMessageW(input, 0x202, 0, (110 << 16) | 40);
            for (int i = 0; i < 25 && externalLaunches < 4; i++) await Task.Delay(100, token);
            await Task.Delay(100, token);
            PostMessageW(input, 0x100, 13, 0); PostMessageW(input, 0x101, 13, 0);
            for (int i = 0; i < 25 && externalLaunches < 5; i++) await Task.Delay(100, token);
            records.Enqueue(new { Case = "KeyboardLink", Input = "Owned posted Enter on natively focused anchor, not hardware", externalLaunches });
            records.Enqueue(new { Case = "ExternalLinksPreserveForm", externalLaunches, unintendedExternalNavigation, clicks, NativeAlive = !browser.WaitForExitAsync(token).IsCompleted });
            if (externalLaunches != 5 || unintendedExternalNavigation != 0 || clicks != 2) throw new InvalidOperationException("Links replaced the form, duplicated a launch, or broke keyboard input.");
            PostMessageW(input, 0x201, 1, (300 << 16) | 40); PostMessageW(input, 0x202, 0, (300 << 16) | 40);
            for(int i=0;i<30&&posts==0;i++) await Task.Delay(100,token);
            records.Enqueue(new { Case="OrdinaryPostbackStaysEmbedded",posts,externalLaunches,NativeAlive=!browser.WaitForExitAsync(token).IsCompleted });
            if(posts!=1||externalLaunches!=5||browser.WaitForExitAsync(token).IsCompleted) throw new InvalidOperationException("Ordinary POST was lost, externalized, or terminated the form host.");
        }
        finally
        {
            File.WriteAllText(Path.Combine(root, "observations.json"), JsonSerializer.Serialize(records.ToArray(), new JsonSerializerOptions { WriteIndented = true }));
            await display.ClearAsync(CancellationToken.None);
            await sink.DisposeAsync();
            var events = Directory.GetFiles(Path.Combine(root, "logs"), "*.jsonl", SearchOption.AllDirectories)
                .SelectMany(File.ReadAllLines).Select(line => JsonDocument.Parse(line)).ToArray();
            try
            {
                var navigation = events.Select(e => e.RootElement.GetProperty("Properties"))
                    .Where(p => p.TryGetProperty("BrowserEvent", out var name) && name.GetString() == "FrameNavigation").ToArray();
                bool unnamedBlankIsChild = navigation.Any(p => p.TryGetProperty("BrowserAddress", out var address) && address.GetString() == "about:blank"
                    && p.GetProperty("MainFrame").ValueKind == JsonValueKind.False && p.GetProperty("BrowserReason").GetString()!.StartsWith("Allowed"));
                bool streamIsChild = navigation.Any(p => p.TryGetProperty("BrowserAddress", out var address) && address.GetString()!.Contains("transport=foreverFrame")
                    && p.GetProperty("MainFrame").ValueKind == JsonValueKind.False);
                records.Enqueue(new { Case = "ComFrameIdentity", UnnamedBlankIsAllowedChild = unnamedBlankIsChild, ForeverFrameIsChild = streamIsChild });
                frameIdentityPass = unnamedBlankIsChild && streamIsChild;
            }
            finally { foreach (var entry in events) entry.Dispose(); }
            File.WriteAllText(Path.Combine(root, "probe.json"), JsonSerializer.Serialize(new { Records = records, Input = "No hardware input; streaming native DOM scenario", Clicks = clicks }, new JsonSerializerOptions { WriteIndented = true }));
            await server.StopAsync();
        }
        if (!frameIdentityPass) throw new InvalidOperationException("Unnamed/streaming frames were not classified by actual COM identity.");
    }
    private delegate bool ChildVisitor(nint window, nint argument);
    [DllImport("user32.dll")] private static extern bool EnumChildWindows(nint parent, ChildVisitor visit, nint argument);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, System.Text.StringBuilder name, int capacity);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);
    [DllImport("user32.dll")] private static extern bool PostMessageW(nint window, uint message, nint parameter, nint data);
}
