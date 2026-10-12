using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using DocView.Browser.Contracts;
using Forms = System.Windows.Forms;

internal static partial class Program
{
    private static int Cookies(string root)
    {
        Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
        var assembly = Assembly.Load("DocView.Browser.LegacyHost");
        var type = assembly.GetType("DocView.Browser.LegacyHost.LegacyCookieBrowser")!;
        using var browser = (Forms.WebBrowser)Activator.CreateInstance(type, true)!;
        using var form = new Forms.Form { Text = "DocView owned legacy cookie proof", Width = 500, Height = 300 };
        browser.Dock = Forms.DockStyle.Fill; form.Controls.Add(browser);
        var server = new TcpListener(IPAddress.Loopback, 0); server.Start();
        int port = ((IPEndPoint)server.LocalEndpoint).Port;
        using var lifetime = new CancellationTokenSource(TimeSpan.FromSeconds(35));
        Guid id = Guid.NewGuid();
        var session = new BrowserBootstrap(id, $"http://127.0.0.1:45000/docview/v1/sessions/{id:D}", new string('A', 64),
            $"http://127.0.0.1:{port}", new("person", true, ""));
        string? failure = "PageCloseNotReceived"; int requests = 0, closeEvents = 0; int[] ids = []; bool nativeCookies = false;
        Task serving = Task.Run(ServeCookiesAsync);
        EventHandler closing = (_, _) =>
        {
            closeEvents++;
            try
            {
                var uri = browser.Url ?? throw new InvalidDataException("MissingNativeUrl");
                var cookie = browser.Document?.Cookie;
                nativeCookies = cookie?.Contains("DlgRez=1", StringComparison.Ordinal) == true && cookie.Contains("RetVal=", StringComparison.Ordinal);
                var result = LegacyCookieSelection.Read(cookie, session, BrowserOrigins.Origin(uri));
                ids = result.Ids;
                failure = nativeCookies && ids.SequenceEqual([12, 25]) && result.Action == "result" ? null : "NativeCookieResultMismatch";
            }
            catch (Exception error) { failure = error.GetType().Name; }
            File.WriteAllText(Path.Combine(root, "cookies-captured.json"), JsonSerializer.Serialize(new
                { Failure = failure, CloseEvents = closeEvents, NativeDocumentCookie = nativeCookies, SelectedIds = ids }));
            form.BeginInvoke(new Action(form.Close));
        };
        var pageClosing = type.GetEvent("PageClosing", BindingFlags.Instance | BindingFlags.NonPublic)!;
        pageClosing.GetAddMethod(true)!.Invoke(browser, [closing]);
        using var deadline = new Forms.Timer { Interval = 30000 };
        browser.DocumentCompleted += (_, _) => File.WriteAllText(Path.Combine(root, "cookies-loaded.json"),
            JsonSerializer.Serialize(new { DocumentCookiePresent = browser.Document?.Cookie?.Contains("RetVal=", StringComparison.Ordinal) == true }));
        deadline.Tick += (_, _) => form.Close();
        form.Shown += (_, _) => { deadline.Start(); browser.Navigate(session.Origin + "/owned-cookie-result"); };
        try { Forms.Application.Run(form); }
        catch (Exception error) { failure = error.GetType().Name; }
        finally
        {
            pageClosing.GetRemoveMethod(true)!.Invoke(browser, [closing]);
            lifetime.Cancel(); server.Stop();
            try { serving.GetAwaiter().GetResult(); }
            catch (Exception error) when (error is OperationCanceledException or SocketException or ObjectDisposedException) { }
            File.WriteAllText(Path.Combine(root, "cookies.json"), JsonSerializer.Serialize(new
            {
                Success = failure is null, Failure = failure, CloseEvents = closeEvents, NativeDocumentCookie = nativeCookies,
                SelectedIds = ids, Requests = requests, AssemblySha256 = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(assembly.Location))),
                ActualProductionBrowserControl = true, ActualLegacyHostNavigation = false, ControlledLoopback = true,
                HttpCallbackUsed = false, JavaScriptCallbackUsed = false, ResourceGateRemoved = false
            }));
        }
        return failure is null ? 0 : 1;

        async Task ServeCookiesAsync()
        {
            while (!lifetime.IsCancellationRequested)
            {
                using var client = await server.AcceptTcpClientAsync(lifetime.Token);
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, false, 1024, true);
                for (int count = 0; count < 32; count++) if (string.IsNullOrEmpty(await reader.ReadLineAsync(lifetime.Token))) break;
                requests++;
                const string html = "<!DOCTYPE html><html><head><meta http-equiv='X-UA-Compatible' content='IE=edge'></head><body>Owned cookie reply<script>document.cookie='DlgRez=1; path=/';document.cookie='RetVal=12%1F%u0418%u0432%u0430%u043D%1E25%1FSecond%20Name; path=/';setTimeout(function(){window.open('', '_self', '');window.close();},1000);</script></body></html>";
                string response = "HTTP/1.1 200 OK\r\nContent-Type: text/html\r\nContent-Length: " + Encoding.ASCII.GetByteCount(html) + "\r\nConnection: close\r\n\r\n" + html;
                await stream.WriteAsync(Encoding.ASCII.GetBytes(response), lifetime.Token);
            }
        }
    }
}
