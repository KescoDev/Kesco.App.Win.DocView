using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Presentation.Wpf;
using Microsoft.Extensions.Logging.Abstractions;

internal static partial class Program
{
    private static int Browser(string root, bool selector = false)
    {
        var application = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var surface = new ContentControl(); var window = new Window { Content = surface, Width = 500, Height = 350, Title = "DocView owned document form proof" };
        string? failure = null; bool loaded = false, cookie = false; int requests = 0; int[] selectedIds = [];
        string package = Environment.GetEnvironmentVariable("DOCVIEW_INCIDENT48_BROWSER_PACKAGE") ?? throw new InvalidOperationException("PinnedBrowserPackageRequired");
        string executable = Path.Combine(package, "BrowserHost/DocView.Browser.Host.exe"), legacy = Path.Combine(package, "LegacyBrowserHost/DocView.Browser.LegacyHost.exe");
        var server = new TcpListener(IPAddress.Loopback, 0); server.Start();
        int port = ((IPEndPoint)server.LocalEndpoint).Port;
        var authentication = new TcpListener(IPAddress.Loopback, 0); authentication.Start();
        int authenticationPort = ((IPEndPoint)authentication.LocalEndpoint).Port;
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        Task serving = Task.WhenAll(Task.Run(() => ServeAsync(server, false)), Task.Run(() => ServeAsync(authentication, true)));
        window.Loaded += async (_, _) =>
        {
            IElectronicFormDisplay? display = null;
            OwnedBrowserProcess? host = null;
            try
            {
                var policy = BrowserCompatibilityConfiguration.Parse(null, new HashSet<string>());
                var metadata = new ElectronicFormMetadata(42, 7, true, false, "http://127.0.0.1:" + port + "/form");
                var navigation = new ElectronicFormNavigationService(new FormReader(metadata), new ElectronicFormNavigationPolicy(), NullLogger.Instance);
                var address = await navigation.ResolveAsync(new DocumentNodeContext(42), 42, Guid.Empty, true, false, null, new HashSet<string>(), lifetime.Token);
                if (selector)
                {
                    var selected = new TaskCompletionSource<EmbeddedSelectionProposal>(TaskCreationOptions.RunContinuationsAsynchronously);
                    host = new(legacy, NullLogger.Instance, (notice, token) =>
                        { if (notice.State == BrowserState.Loaded) loaded = true; return ValueTask.CompletedTask; },
                        (proposal, token) => { selected.TrySetResult(proposal); return Task.FromResult(new EmbeddedSelectionReply(proposal.MessageId, proposal.SessionId, "accepted")); });
                    string origin = BrowserOrigins.Origin(address); Guid session = Guid.NewGuid();
                    await host.StartAsync(new System.Windows.Interop.WindowInteropHelper(window).Handle, 500, 300, new HashSet<string> { origin }, lifetime.Token);
                    await host.NavigateAsync(address, new(session, "", new string('A', 64),
                        origin, new("person", true, ""), CookieResponseOnly: true), lifetime.Token);
                    var proposal = await selected.Task.WaitAsync(TimeSpan.FromSeconds(10), lifetime.Token);
                    selectedIds = proposal.Ids;
                    if (proposal.Action != "result" || !selectedIds.SequenceEqual([12, 25])) throw new InvalidOperationException("ActualCookieSelectionNotConfirmed");
                    return;
                }
                var type = typeof(ElectronicFormPrintWorker).Assembly.GetType("DocView.Presentation.Wpf.ElectronicFormDisplay")!;
                display = (IElectronicFormDisplay)Activator.CreateInstance(type, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                    null, [surface, executable, new HashSet<string>(), NullLogger.Instance, policy], null)!;
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                display.StateChanged += state => { if (state == ElectronicFormDisplayState.Loaded) { loaded = true; ready.TrySetResult(); } };
                await display.ShowDocumentAsync(address, lifetime.Token);
                await ready.Task.WaitAsync(TimeSpan.FromSeconds(20), lifetime.Token);
                if (!loaded || !cookie || requests < 3) throw new InvalidOperationException("ActualRedirectCookieNavigationNotConfirmed");
            }
            catch (Exception error) { failure = error.ToString(); }
            finally
            {
                if (display is not null) await display.ClearAsync(CancellationToken.None);
                if (host is not null) await host.DisposeAsync();
                lifetime.Cancel(); server.Stop(); authentication.Stop();
                try { await serving; } catch (OperationCanceledException) { } catch (SocketException) when (lifetime.IsCancellationRequested) { }
                File.WriteAllText(Path.Combine(root, "browser.json"), JsonSerializer.Serialize(new { Success = failure is null, Failure = failure,
                    Loaded = loaded, CookieAcrossSameOriginRedirect = cookie, HttpRequests = requests, ActualNativeHost = true, Engine = "Legacy",
                    HostSha256 = File.Exists(legacy) ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(legacy))) : null,
                    SelectorCookieResult = selector, SelectedIds = selectedIds, HttpOrJavaScriptCallbackUsed = false,
                    NavigationAllowListEnforced = BrowserOrigins.EnforceNavigationOrigins, UnlistedAuthenticationRedirect = true,
                    AuthorizedMetadataPort = "Controlled", EmptyEnvironmentOrigins = true, RealDatabaseUrl = false, ProductionEndpoint = false }));
                window.Close(); application.Shutdown(failure is null ? 0 : 1);
            }
        };
        application.Run(window); return failure is null ? 0 : 1;

        async Task ServeAsync(TcpListener listening, bool authenticationService)
        {
            while (!lifetime.IsCancellationRequested)
            {
                using var client = await listening.AcceptTcpClientAsync(lifetime.Token);
                await using var stream = client.GetStream(); var headers = new List<string>();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                for (int count = 0; count < 32; count++) { var line = await reader.ReadLineAsync(lifetime.Token); if (string.IsNullOrEmpty(line)) break; headers.Add(line); }
                Interlocked.Increment(ref requests); string response;
                if (authenticationService)
                    response = "HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:" + port + "/verified\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                else if (headers.FirstOrDefault()?.Contains("/form?", StringComparison.Ordinal) == true)
                    response = "HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:" + authenticationPort + "/auth\r\nSet-Cookie: DocViewOwnedProof=1; Path=/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
                else
                {
                    cookie |= headers.Any(x => x.StartsWith("Cookie:", StringComparison.OrdinalIgnoreCase) && x.Contains("DocViewOwnedProof=1", StringComparison.Ordinal));
                    string html = selector ? "<!DOCTYPE html><html><head><meta http-equiv='X-UA-Compatible' content='IE=edge'></head><body>Owned cookie reply<script>document.cookie='DlgRez=1; path=/';document.cookie='RetVal=12%1F%u0418%u0432%u0430%u043D%1E25%1FSecond%20Name; path=/';setTimeout(function(){window.open('', '_self', '');window.close();},1000);</script></body></html>" :
                        "<html><head><title>DocView owned form</title></head><body>Document form loaded.</body></html>";
                    response = "HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: " + Encoding.ASCII.GetByteCount(html) + "\r\nConnection: close\r\n\r\n" + html;
                }
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response), lifetime.Token);
            }
        }
    }
    private sealed class FormReader(ElectronicFormMetadata metadata) : IElectronicFormReader
    {
        public Task<ElectronicFormMetadata?> ReadFormAsync(DocumentReadContext context, int id, CancellationToken token) => Task.FromResult<ElectronicFormMetadata?>(metadata);
    }
}
