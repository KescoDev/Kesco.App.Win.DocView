using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using DocView.Browser.Contracts;
using DocView.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

internal static partial class Program
{
    [STAThread]
    private static int Main(string[] args) => args[1] switch
    { "Browser" => Browser(args[0]), "BrowserDiagnostic" => Browser(args[0], true), "Focus" => Focus(args[0]), "Visuals" => Visuals(args[0]),
      "Desktop52" => Desktop52(args[0], false), "Fatal52" => Desktop52(args[0], true), "Fallback52" => Fallback52(args[0]), "Paused53" => Paused53(args[0]), "FocusPreflight52" => FocusPreflight52(args[0]), "FocusRoutes52" => Desktop52(args[0], false, true), _ => 2 };
    private static int Browser(string root, bool diagnosticOnly = false)
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var window = new Window { Title = "DocView A50 owned native browser proof", Width = 600, Height = 450, Content = new Grid() };
        string? failure = null; var outcomes = new List<object>();
        window.Loaded += async (_, _) =>
        {
            await using var provider = new JsonFileLoggerProvider(new DocViewLoggingOptions { Directory = Path.Combine(root, "logs") });
            using var logging = DocViewLoggingComposition.CreateFactory(provider);
            var logger = logging.CreateLogger("Forms50.Proof");
            using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(140));
            WebApplication? server = null; OwnedBrowserProcess? host = null;
            var marks = new ConcurrentDictionary<string, int>();
            try
            {
                var builder = WebApplication.CreateSlimBuilder(); builder.Logging.ClearProviders();
                builder.WebHost.UseUrls("http://127.0.0.1:0"); builder.Services.AddSignalR(); server = builder.Build();
                server.Use(async (context, next) => { marks.AddOrUpdate("request:" + context.Request.Path, 1, (_, n) => n + 1); await next(context); });
                server.MapHub<ProofHub>("/hub");
                server.MapGet("/mark/{name}", (string name) => { marks.AddOrUpdate(name, 1, (_, n) => n + 1); return "ok"; });
                server.MapGet("/external.js", () => Results.Text("function fixtureClick(){document.getElementById('result').innerText='clicked';(new Image()).src='/mark/click';}", "text/javascript"));
                server.MapGet("/slow", async context =>
                { await Task.Delay(TimeSpan.FromSeconds(22), context.RequestAborted); marks.TryAdd("slow-response", 1); context.Response.ContentType = "text/html"; await context.Response.WriteAsync(Html, context.RequestAborted); });
                server.MapGet("/form", () => Results.Text(Html, "text/html"));
                server.MapGet("/card.aspx", () => Results.Text("<!DOCTYPE html><html><body>Employee profile fixture</body></html>", "text/html"));
                server.MapGet("/close", () => Results.Text(Html.Replace("setTimeout(signalr,300);", "setTimeout(function(){window.close();},500);setTimeout(signalr,300);"), "text/html"));
                await server.StartAsync(lifetime.Token);
                string address = server.Urls.Single();
                string source = Directory.GetCurrentDirectory();
                string executable = Path.Combine(source, "src/DocView.Browser.LegacyHost/bin/tiff/Managed/Release/net10.0-windows/win-x64/DocView.Browser.LegacyHost.exe");
                var origin = new HashSet<string> { address };
                host = Create(); await host.StartAsync(new WindowInteropHelper(window).Handle, 570, 390, origin, lifetime.Token);
                var watch = Stopwatch.StartNew(); await host.NavigateAsync(new(address + (diagnosticOnly ? "/form" : "/slow")), null, lifetime.Token);
                if (!diagnosticOnly && watch.Elapsed.TotalSeconds < 20) throw new InvalidOperationException("SlowLoadWasNotExercised");
                outcomes.Add(new { Case = diagnosticOnly ? "DiagnosticMainDocument" : "SlowMainDocumentOver20Seconds", Passed = true, ElapsedMs = watch.ElapsedMilliseconds });
                await UntilAsync(() => marks.ContainsKey("click") && marks.ContainsKey("validated") && ProofHub.Connects > 0);
                int connections = ProofHub.Connects; ProofHub.Disconnect();
                await UntilAsync(() => ProofHub.Connects > connections);
                await Task.Delay(TimeSpan.FromSeconds(diagnosticOnly ? 3 : 32), lifetime.Token);
                var observation = host.WaitForExitAsync(lifetime.Token);
                if (observation.IsCompleted) throw new InvalidOperationException("LoadedFormExitedDuringSignalRIdle");
                outcomes.Add(new { Case = "ActualSignalRWebSocketConnectReconnectAndIdle", Passed = true, Connections = ProofHub.Connects, IdleSeconds = diagnosticOnly ? 3 : 32,
                    Onload = marks.ContainsKey("onload"), ButtonHandler = marks.ContainsKey("click"), InputValidation = marks.ContainsKey("validated"), DiagnosticOnly = diagnosticOnly,
                    OtherTransports = "NOT_RUN" });
                await host.DisposeAsync(); host = null;
                var profileType = typeof(DocView.Presentation.Wpf.ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.EmployeeProfileWindow")!;
                var profile = (Window)Activator.CreateInstance(profileType, BindingFlags.Instance | BindingFlags.NonPublic, null,
                    [new Uri(address + "/card.aspx?id=42"), 42, logger], null)!;
                profile.Owner = window; profile.Show();
                await UntilAsync(() => marks.ContainsKey("request:/card.aspx"));
                var profileStartup = (Task)profileType.GetField("startup", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(profile)!;
                await profileStartup.WaitAsync(lifetime.Token);
                profile.Close();
                await ((Task)profileType.GetProperty("Completion", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(profile)!).WaitAsync(lifetime.Token);
                outcomes.Add(new { Case = "OwnedEmployeeProfileMainDocumentAndClose", Passed = true, EmployeeId = 42, NativeWrites = false });
                int slowBefore = marks.GetValueOrDefault("request:/slow");
                var pendingProfile = (Window)Activator.CreateInstance(profileType, BindingFlags.Instance | BindingFlags.NonPublic, null,
                    [new Uri(address + "/slow"), 43, logger], null)!;
                pendingProfile.Owner = window; pendingProfile.Show();
                await UntilAsync(() => marks.GetValueOrDefault("request:/slow") > slowBefore);
                var closeWatch = Stopwatch.StartNew(); pendingProfile.Close();
                await ((Task)profileType.GetProperty("Completion", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(pendingProfile)!).WaitAsync(lifetime.Token);
                if (pendingProfile.IsVisible || closeWatch.Elapsed > TimeSpan.FromSeconds(10)) throw new InvalidOperationException("PendingEmployeeProfileCloseDidNotDrain");
                outcomes.Add(new { Case = "OwnedEmployeeProfileCloseDuringMainDocumentLoad", Passed = true, ElapsedMs = closeWatch.ElapsedMilliseconds });
                host = Create();
                await host.StartAsync(new WindowInteropHelper(window).Handle, 570, 390, origin, lifetime.Token);
                await host.NavigateAsync(new(address + "/close"), null, lifetime.Token);
                await Task.Delay(TimeSpan.FromSeconds(3), lifetime.Token);
                if (host.WaitForExitAsync(lifetime.Token).IsCompleted) throw new InvalidOperationException("PageClosedDesktopOwnedHost");
                outcomes.Add(new { Case = "PageScriptCloseAttemptDoesNotTerminateDesktopOwnedHost", Passed = true });
                await host.DisposeAsync(); host = Create();
                await host.StartAsync(new WindowInteropHelper(window).Handle, 570, 390, origin, lifetime.Token);
                bool refused = false;
                try { await host.NavigateAsync(new(address + "/missing"), null, lifetime.Token); }
                catch (BrowserProcessException) { refused = true; }
                if (!refused) throw new InvalidOperationException("ActualHttp404WasNotRefused");
                outcomes.Add(new { Case = "ActualMainDocument404", Passed = true });
                await host.DisposeAsync(); host = Create();
                await host.StartAsync(new WindowInteropHelper(window).Handle, 570, 390, origin, lifetime.Token);
                await host.NavigateAsync(new(address + "/form"), null, lifetime.Token);
                var ownedProcess = (Process)typeof(OwnedBrowserProcess).GetField("process", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(host)!;
                logger.LogInformation("Fixture terminating exact owned browser {BrowserProcessId} for unexpected-exit observation", ownedProcess.Id);
                ownedProcess.Kill(); int unexpectedExit = await host.WaitForExitAsync(lifetime.Token);
                if (unexpectedExit == 0) throw new InvalidOperationException("ForcedOwnedExitUnexpectedlyZero");
                outcomes.Add(new { Case = "UnexpectedExactOwnedHostExit", Passed = true, ExitCode = unexpectedExit });
                await host.DisposeAsync(); host = Create();
                await host.StartAsync(new WindowInteropHelper(window).Handle, 570, 390, origin, lifetime.Token);
                using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                var pending = host.NavigateAsync(new(address + "/slow"), null, cancellation.Token); cancellation.Cancel();
                try { await pending; throw new InvalidOperationException("CancellationNotPropagated"); }
                catch (OperationCanceledException) { outcomes.Add(new { Case = "CallerCancellation", Passed = true }); }
                OwnedBrowserProcess Create() => new(executable, logger, (_, _) => ValueTask.CompletedTask,
                    (_, _) => throw new InvalidOperationException("NoSelectorInFixture"));
                async Task UntilAsync(Func<bool> check)
                {
                    using var budget = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); budget.CancelAfter(TimeSpan.FromSeconds(12));
                    while (!check()) await Task.Delay(50, budget.Token);
                }
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (host is not null) await host.DisposeAsync();
                if (server is not null) { await server.StopAsync(); await server.DisposeAsync(); }
                await provider.DisposeAsync();
                var events = Directory.GetFiles(Path.Combine(root, "logs"), "*.jsonl", SearchOption.AllDirectories)
                    .SelectMany(File.ReadAllLines).Select(line => JsonDocument.Parse(line)).ToArray();
                var names = events.Select(json => json.RootElement.GetProperty("Properties")).Where(p => p.TryGetProperty("BrowserEvent", out _))
                    .Select(p => p.GetProperty("BrowserEvent").GetString()).ToArray();
                bool nativeScriptError = names.Contains("ScriptError"), navigationError = names.Contains("NavigationError");
                if (failure is null && (!nativeScriptError || !navigationError)) failure = "ActualNativeScriptOrNavigationDiagnosticMissing";
                File.WriteAllText(Path.Combine(root, "browser.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure, Cases = outcomes,
                    NativeScriptErrorInJsonl = nativeScriptError, NativeNavigationErrorInJsonl = navigationError,
                    Events = names, Marks = marks, Engine = "Legacy", ActualHost = true, RealDomain = false, SignalRImplementedByFixturePage = true }));
                foreach (var json in events) json.Dispose();
                window.Close(); application.Shutdown(failure is null ? 0 : 1);
            }
        };
        application.Run(window); return failure is null ? 0 : 1;
    }
    private const string Html = """
        <!DOCTYPE html><html><head><meta http-equiv="X-UA-Compatible" content="IE=edge">
        <script src="/external.js"></script></head>
        <body onload="setTimeout(fixtureLoaded,1000)"><input id="value" value="ok"><button id="button" onclick="fixtureClick()">Fixture action</button><div id="result"></div><img src="/missing-resource.png">
        <script>
        function signalr(){var s=new WebSocket('ws://'+location.host+'/hub');s.onopen=function(){s.send('{"protocol":"json","version":1}\u001e');};s.onmessage=function(e){document.getElementById('result').innerText='SignalR';};s.onclose=function(){setTimeout(signalr,300);};window.fixtureConnection=s;}
        function fixtureLoaded(){(new Image()).src='/mark/onload';document.getElementById('button').click();if(document.getElementById('value').value==='ok'){(new Image()).src='/mark/validated';}setTimeout(signalr,300);setTimeout(function(){(new Image()).src='/mark/script-failure-fired';throw new Error('Forms50SyntheticScriptFailure');},800);}
        </script></body></html>
        """;
}

public sealed class ProofHub : Hub
{
    internal static int Connects;
    private static readonly ConcurrentDictionary<string, HubCallerContext> contexts = new();
    public override Task OnConnectedAsync() { Interlocked.Increment(ref Connects); contexts[Context.ConnectionId] = Context; return base.OnConnectedAsync(); }
    public override Task OnDisconnectedAsync(Exception? exception) { contexts.TryRemove(Context.ConnectionId, out _); return base.OnDisconnectedAsync(exception); }
    internal static void Disconnect() { foreach (var context in contexts.Values) context.Abort(); }
}
