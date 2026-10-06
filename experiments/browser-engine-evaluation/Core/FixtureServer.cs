using System.Net;
using System.Net.Sockets;
using System.Text;

namespace DocView.BrowserEvaluation;

/// <summary>Owned serial synthetic HTTP fixture on numeric loopback; no URL ACL, production data or arbitrary filesystem serving.</summary>
/// <remarks>One request in flight, headers 8 KiB/body 16 KiB, five-second read/write budget. Owner cancellation stops
/// accept and active reads; DisposeAsync observes the consumer. The fixture intentionally is not a production web server.</remarks>
public sealed class FixtureServer : IAsyncDisposable
{
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource lifetime = new();
    private readonly Task consumer;
    private int saves;
    /// <summary>Ephemeral origin allowed by this experiment's browser policy.</summary>
    public Uri Origin { get; }
    /// <summary>Count of valid synthetic POST saves, without storing submitted content.</summary>
    public int Saves => Volatile.Read(ref saves);
    /// <summary>Starts exactly one owned async request consumer.</summary>
    public FixtureServer()
    {
        listener.Start(8); Origin = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        consumer = ConsumeAsync();
    }
    private async Task ConsumeAsync()
    {
        try
        {
            while (!lifetime.IsCancellationRequested)
            {
                using var client = await listener.AcceptTcpClientAsync(lifetime.Token).ConfigureAwait(false);
                using var budget = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                budget.CancelAfter(TimeSpan.FromSeconds(5));
                try { await ServeAsync(client.GetStream(), budget.Token).ConfigureAwait(false); }
                catch (Exception error) when (error is IOException or OperationCanceledException or InvalidDataException) { }
            }
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (SocketException) when (lifetime.IsCancellationRequested) { }
    }
    private async Task ServeAsync(NetworkStream stream, CancellationToken token)
    {
        var header = new List<byte>(512); byte[] one = new byte[1];
        while (header.Count < 8192)
        {
            await stream.ReadExactlyAsync(one, token).ConfigureAwait(false); header.Add(one[0]);
            if (header.Count >= 4 && header[^4] == 13 && header[^3] == 10 && header[^2] == 13 && header[^1] == 10) break;
        }
        if (header.Count >= 8192) throw new InvalidDataException("HeaderBound");
        string[] lines = Encoding.ASCII.GetString(header.ToArray()).Split("\r\n");
        string[] request = lines[0].Split(' '); if (request.Length != 3) throw new InvalidDataException("Request");
        int length = 0;
        foreach (string line in lines.Skip(1))
        {
            if (line.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Encoding");
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) &&
                (!int.TryParse(line[15..].Trim(), out length) || length is < 0 or > 16384)) throw new InvalidDataException("BodyBound");
        }
        byte[] body = new byte[length]; await stream.ReadExactlyAsync(body, token).ConfigureAwait(false);
        string path = request[1].Split('?', 2)[0]; string status = "200 OK", type = "text/html; charset=utf-8", extra = "";
        string content;
        switch ((request[0], path))
        {
            case ("GET", "/static"): content = Static; break;
            case ("GET", "/form"): content = Form; break;
            case ("GET", "/frame"): content = "<script>chrome.webview.postMessage('untrusted-frame')</script>"; break;
            case ("GET", "/download"): content = "synthetic"; extra = "Content-Disposition: attachment; filename=fixture.txt\r\n"; break;
            case ("GET", "/redirect"): status = "302 Found"; extra = "Location: /static\r\n"; content = ""; break;
            case ("POST", "/save") when Encoding.UTF8.GetString(body) == "{\"value\":\"synthetic\"}":
                Interlocked.Increment(ref saves); type = "application/json"; content = "{\"saved\":true}"; break;
            default: status = "404 Not Found"; content = "fixture-missing"; break;
        }
        byte[] bytes = Encoding.UTF8.GetBytes(content);
        byte[] response = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\nConnection: close\r\nCache-Control: no-store\r\n{extra}\r\n");
        await stream.WriteAsync(response, token).ConfigureAwait(false); await stream.WriteAsync(bytes, token).ConfigureAwait(false); await stream.FlushAsync(token).ConfigureAwait(false);
    }
    /// <summary>Static UTF-8 fixture shared by measurements; no remote resources.</summary>
    public const string Static = "<!doctype html><meta charset=utf-8><title>DocView evaluation</title><style>body{font:18px sans-serif;margin:24px}article{border:1px solid #889;padding:24px}</style><article id=document><h1>Синтетический документ</h1><p>HTML / CSS — fixture only.</p></article>";
    /// <summary>Interactive fixture exercises DOM validation, AJAX POST, cookie and neutral embedded selection handshake.</summary>
    public const string Form = """
        <!doctype html><meta charset=utf-8><title>DocView evaluation form</title>
        <style>body{font:18px sans-serif;margin:24px}input,button{font:inherit;margin:8px;padding:8px}#state{color:#246}</style>
        <h1>Синтетическая форма</h1><form id=form><input id=value required><button id=save>Сохранить</button></form><p id=state>pending</p>
        <iframe src=/frame title="Untrusted frame fixture"></iframe>
        <script>
        let bootstrap; let replies=0; document.cookie='fixture=synthetic; SameSite=Strict';
        chrome.webview.addEventListener('message',e=>{if(e.data.type==='docview-bootstrap')bootstrap=e.data;
          if(e.data.type==='docview-selection-reply'){replies++;document.querySelector('#state').textContent='acknowledged';}});
        document.querySelector('#form').addEventListener('submit',async e=>{e.preventDefault();if(!e.target.reportValidity()||!bootstrap)return;
          const r=await fetch('/save',{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify({value:document.querySelector('#value').value})});
          if(!(await r.json()).saved)return; document.querySelector('#state').textContent='saved';
          chrome.webview.postMessage(JSON.stringify({type:'docview-selection',version:1,messageId:crypto.randomUUID(),sessionId:bootstrap.sessionId,
            capability:bootstrap.capability,action:'result',kind:'person',ids:[42]})); });
        </script>
        """;
    /// <summary>Stops this listener and drains only its request consumer.</summary>
    public async ValueTask DisposeAsync()
    { lifetime.Cancel(); listener.Stop(); await consumer.ConfigureAwait(false); lifetime.Dispose(); }
}
