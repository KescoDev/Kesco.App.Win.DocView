using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using DocView.Browser.Contracts;

namespace DocView.BrowserEvaluation.Checks;

/// <summary>Finite headless checks; no WebView2 package, WPF startup or machine/production integrations.</summary>
internal static class Program
{
    private static async Task<int> Main()
    {
        var cases = new List<(string Name, Func<Task> Run)>();
        void Add(string name, Action action) => cases.Add((name, () => { action(); return Task.CompletedTask; }));
        Uri origin = new("http://127.0.0.1:45678/"); string address = new Uri(origin, "form").AbsoluteUri;
        BridgePolicy Ready(out BrowserBootstrap bootstrap)
        { var policy = new BridgePolicy(origin); bootstrap = policy.Begin(address); Require(policy.Complete(address)); return policy; }
        string Proposal(BrowserBootstrap b, Guid? id = null) => JsonSerializer.Serialize(new
        { type = "docview-selection", version = 1, messageId = id ?? Guid.NewGuid(), sessionId = b.SessionId, capability = b.Capability, action = "result", kind = "person", ids = new[] { 42 } });
        Add("Trusted current main document accepts one proposal and one reply", () =>
        { var p = Ready(out var b); var message = p.Accept(address, true, Proposal(b)); Require(message is not null); Require(p.Reply(b.SessionId, message!.MessageId)); Require(!p.Reply(b.SessionId, message.MessageId)); });
        Add("Before successful navigation no proposal is accepted", () =>
        { var p = new BridgePolicy(origin); var b = p.Begin(address); Require(p.Accept(address, true, Proposal(b)) is null); });
        Add("Subframe cannot impersonate current session", () =>
        { var p = Ready(out var b); Require(p.Accept(address, false, Proposal(b)) is null); });
        Add("Actual foreign origin refused", () =>
        { var p = Ready(out var b); Require(p.Accept("http://127.0.0.1:45679/form", true, Proposal(b)) is null); });
        Add("Different same-origin document refused", () =>
        { var p = Ready(out var b); Require(p.Accept(new Uri(origin, "static").AbsoluteUri, true, Proposal(b)) is null); });
        Add("Well-shaped wrong capability refused independently of parsing", () =>
        {
            var p = Ready(out var b); string changed = (b.Capability[0] == 'A' ? "B" : "A") + b.Capability[1..];
            Require(p.Accept(address, true, Proposal(b).Replace(b.Capability, changed, StringComparison.Ordinal)) is null);
        });
        Add("Navigation invalidates session capability and pending replies", () =>
        { var p = Ready(out var b); var accepted = p.Accept(address, true, Proposal(b))!; var next = p.Begin(address); Require(p.Complete(address)); Require(p.Accept(address, true, Proposal(b)) is null); Require(!p.Reply(b.SessionId, accepted.MessageId)); Require(p.Accept(address, true, Proposal(next)) is not null); });
        Add("Close rejects late message reply and navigation", () =>
        { var p = Ready(out var b); var accepted = p.Accept(address, true, Proposal(b))!; p.Close(); Require(p.Accept(address, true, Proposal(b)) is null); Require(!p.Reply(b.SessionId, accepted.MessageId)); Require(!p.Complete(address) && !p.Allows(address)); });
        Add("Pending message limit sixteen and duplicate ID refusal", () =>
        { var p = Ready(out var b); Guid first = Guid.NewGuid(); Require(p.Accept(address, true, Proposal(b, first)) is not null); Require(p.Accept(address, true, Proposal(b, first)) is null); for (int i = 1; i < 16; i++) Require(p.Accept(address, true, Proposal(b)) is not null); Require(p.Accept(address, true, Proposal(b)) is null); Require(p.Reply(b.SessionId, first)); Require(p.Accept(address, true, Proposal(b)) is not null); });
        foreach (var mutation in new (string Name, Func<string, string> Change)[]
        {
            ("Malformed JSON", _ => "{"), ("Unknown member", s => s[..^1] + ",\"origin\":\"trusted\"}"),
            ("Duplicate member", s => s[..^1] + ",\"version\":1}"), ("Wrong version", s => s.Replace("\"version\":1", "\"version\":2")),
            ("Negative ID", s => s.Replace("[42]", "[-1]")), ("Duplicate ID", s => s.Replace("[42]", "[42,42]")),
            ("Wrong capability", s => s.Replace("\"capability\":\"", "\"capability\":\"A")),
            ("Oversize UTF8", _ => new string('Ж', BrowserProtocol.MaxBytes)),
            ("Unknown action", s => s.Replace("\"result\"", "\"write-sql\"")), ("Wrong kind", s => s.Replace("\"person\"", "\"file\""))
        }) Add(mutation.Name + " denied without throw", () => { var p = Ready(out var b); Require(p.Accept(address, true, mutation.Change(Proposal(b))) is null); });
        foreach (string uri in new[] { "file:///c:/fixture.html", "javascript:alert(1)", "data:text/html,test", "https://127.0.0.1:45678/form", "http://user@127.0.0.1:45678/form", "http://127.0.0.1:45679/form" })
            Add("Resource scheme/origin refused " + uri.Split(':')[0], () => Require(!new BridgePolicy(origin).Allows(uri)));
        cases.Add(("Neutral protocol roundtrip and oversize prefix bound", async () =>
        {
            using var stream = new MemoryStream(); var notice = new BrowserNotice(1, Guid.NewGuid(), BrowserState.Loaded);
            await BrowserProtocol.WriteAsync(stream, notice, CancellationToken.None); stream.Position = 0;
            Require(await BrowserProtocol.ReadAsync<BrowserNotice>(stream, CancellationToken.None) == notice);
            using var invalid = new MemoryStream(BitConverter.GetBytes(BrowserProtocol.MaxBytes + 1));
            try { await BrowserProtocol.ReadAsync<BrowserNotice>(invalid, CancellationToken.None); throw new InvalidOperationException("ExpectedBound"); }
            catch (InvalidDataException) { }
        }
        ));
        cases.Add(("Actual fixture static form POST redirect and server save count", async () =>
        {
            await using var fixture = new FixtureServer(); using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            Require((await http.GetStringAsync(new Uri(fixture.Origin, "static"))).Contains("Синтетический документ", StringComparison.Ordinal));
            Require((await http.GetStringAsync(new Uri(fixture.Origin, "form"))).Contains("reportValidity", StringComparison.Ordinal));
            using var response = await http.PostAsync(new Uri(fixture.Origin, "save"), new StringContent("{\"value\":\"synthetic\"}", Encoding.UTF8, "application/json"));
            Require(response.IsSuccessStatusCode && fixture.Saves == 1);
            Require((await http.GetStringAsync(new Uri(fixture.Origin, "redirect"))).Contains("Синтетический документ", StringComparison.Ordinal));
        }
        ));
        cases.Add(("Owner dispose cancels stalled request and accept promptly", async () =>
        {
            var fixture = new FixtureServer(); using var socket = new TcpClient(); await socket.ConnectAsync("127.0.0.1", fixture.Origin.Port);
            await socket.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET /static HTTP/1.1\r\n"));
            await fixture.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(1));
        }
        ));
        cases.Add(("Fixture rejects oversize body before allocating body", async () =>
        {
            await using var fixture = new FixtureServer(); using var socket = new TcpClient(); await socket.ConnectAsync("127.0.0.1", fixture.Origin.Port);
            await socket.GetStream().WriteAsync(Encoding.ASCII.GetBytes("POST /save HTTP/1.1\r\nContent-Length: 10000000\r\n\r\n"));
            byte[] one = new byte[1]; Require(await socket.GetStream().ReadAsync(one).AsTask().WaitAsync(TimeSpan.FromSeconds(1)) == 0); Require(fixture.Saves == 0);
        }
        ));
        int passed = 0;
        foreach (var test in cases)
        {
            try { await test.Run().WaitAsync(TimeSpan.FromSeconds(10)); passed++; Console.WriteLine("PASS " + test.Name); }
            catch (Exception error) { Console.WriteLine("FAIL " + test.Name + " " + error.GetType().Name); }
        }
        Console.WriteLine($"Executed={cases.Count} Passed={passed} Failed={cases.Count - passed} Skipped=0");
        return passed == cases.Count ? 0 : 1;
    }
    private static void Require(bool value) { if (!value) throw new InvalidOperationException("AssertionFailed"); }
}
