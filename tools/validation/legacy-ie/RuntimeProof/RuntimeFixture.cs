using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DocView.LegacyIe.RuntimeProof;

/// <summary>Owned loopback-only synthetic fixture with bounded requests; never accesses SQL/archive/production.</summary>
/// <remarks>Two independent exact origins measure attempted subresource access. Only fixed counts leave this process.
/// The negative endpoint deliberately accepts known synthetic requests so network denial can be measured honestly.</remarks>
internal sealed class RuntimeFixture : IAsyncDisposable
{
    private readonly TcpListener allowed = new(IPAddress.Loopback, 0), denied = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource lifetime = new();
    private readonly ConcurrentDictionary<string, int> negative = new(StringComparer.Ordinal);
    private Task? allowedTask, deniedTask;
    private int disconnects, negativeConnections;
    internal Uri Origin { get; private set; } = null!;
    internal IReadOnlyDictionary<string, int> NegativeRequests => new Dictionary<string, int>(negative);
    internal int ClientDisconnects => Volatile.Read(ref disconnects);
    internal int NegativeConnections => Volatile.Read(ref negativeConnections);

    internal void Start()
    {
        allowed.Start(2); denied.Start(2);
        Origin = new($"http://127.0.0.1:{((IPEndPoint)allowed.LocalEndpoint).Port}");
        allowedTask = ServeAsync(allowed, false); deniedTask = ServeAsync(denied, true);
    }

    private async Task ServeAsync(TcpListener listener, bool negativeOrigin)
    {
        try
        {
            for (int number = 0; number < 64 && !lifetime.IsCancellationRequested; number++)
            {
                using var client = await listener.AcceptTcpClientAsync(lifetime.Token);
                if (negativeOrigin) Interlocked.Increment(ref negativeConnections);
                using var deadline = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                deadline.CancelAfter(TimeSpan.FromSeconds(5));
                try
                {
                    using var stream = client.GetStream();
                    byte[] buffer = new byte[8192]; int count = 0;
                    while (count < buffer.Length)
                    {
                        int read = await stream.ReadAsync(buffer.AsMemory(count), deadline.Token);
                        if (read == 0) break;
                        count += read;
                        if (Encoding.ASCII.GetString(buffer, 0, count).Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                    }
                    string first = Encoding.ASCII.GetString(buffer, 0, count).Split("\r\n", 2)[0];
                    string[] parts = first.Split(' ');
                    // Speculative connections without an HTTP request are not successful resource GETs.
                    if (parts.Length != 3 || parts[0] != "GET" || !parts[1].StartsWith('/'))
                    { Interlocked.Increment(ref disconnects); continue; }
                    string path = parts[1];
                    string body, type = "text/html; charset=utf-8", extra = "";
                    if (negativeOrigin)
                    {
                        string kind = path.Trim('/').Split('?', 2)[0];
                        if (kind is not ("frame" or "script" or "css" or "image" or "xhr")) kind = "other";
                        negative.AddOrUpdate(kind, 1, (_, value) => value + 1);
                        if (kind == "script") { type = "application/javascript"; body = "window.docviewNegativeScript=true;"; }
                        else if (kind == "css") { type = "text/css"; body = "body { border: 1px solid black; }"; }
                        else body = "<!doctype html><html><body>synthetic resource</body></html>";
                    }
                    else
                    {
                        if (path == "/mode8") extra = "X-UA-Compatible: IE=8\r\n";
                        if (path == "/mode11") extra = "X-UA-Compatible: IE=11\r\n";
                        string deniedOrigin = $"http://127.0.0.1:{((IPEndPoint)denied.LocalEndpoint).Port}";
                        string resources = path == "/negative" ?
                            $"<iframe src='{deniedOrigin}/frame'></iframe><script src='{deniedOrigin}/script'></script>" +
                            $"<link rel='stylesheet' href='{deniedOrigin}/css'><img src='{deniedOrigin}/image'>" +
                            $"<script>try{{var r=new XMLHttpRequest();r.open('GET','{deniedOrigin}/xhr',true);r.send();}}catch(e){{}}" +
                            "window.open('/popup');</script>" : "";
                        body = "<!doctype html><html><head><title>DocView runtime fixture</title></head><body>" +
                            "<input id='proofInput' value=''><script>function docviewProof(){document.getElementById('proofInput').value='synthetic';return 171;}" +
                            "function docviewMode(){return document.documentMode||0;}</script>" + resources + "</body></html>";
                    }
                    byte[] payload = Encoding.UTF8.GetBytes(body);
                    string headers = "HTTP/1.1 200 OK\r\nConnection: close\r\nCache-Control: no-store\r\n" +
                        extra + $"Content-Type: {type}\r\nContent-Length: {payload.Length}\r\n\r\n";
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(headers), deadline.Token);
                    await stream.WriteAsync(payload, deadline.Token);
                }
                catch (Exception error) when (error is IOException or SocketException ||
                    error is OperationCanceledException && deadline.IsCancellationRequested)
                { Interlocked.Increment(ref disconnects); }
            }
        }
        catch (Exception error) when (lifetime.IsCancellationRequested &&
            error is OperationCanceledException or SocketException or ObjectDisposedException)
        { }
    }

    public async ValueTask DisposeAsync()
    {
        lifetime.Cancel(); allowed.Stop(); denied.Stop();
        foreach (Task? task in new[] { allowedTask, deniedTask }) if (task is not null)
            try { await task; } catch (Exception error) when (error is OperationCanceledException or SocketException) { }
        lifetime.Dispose();
    }
}
