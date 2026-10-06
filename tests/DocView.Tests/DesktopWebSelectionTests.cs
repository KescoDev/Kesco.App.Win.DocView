using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using DocView.Application;
using DocView.Browser.Contracts;
using DocView.Domain;
using DocView.Infrastructure;
using DocView.Presentation.Core;
using DocView.Simulation;
using Microsoft.Extensions.Logging.Abstractions;

namespace DocView.Tests;

/// <summary>B10 shared Application selection contract exercised through real loopback HTTP and private IPC framing.</summary>
public sealed class DesktopWebSelectionTests
{
    private static WebSelectionBroker Broker() => new(new SimulatedWebSelectionValidator([1, 2, 3], [1, 2, 3], (_, token) => Task.FromResult(!token.IsCancellationRequested)));
    [Fact]
    public async Task BothReturnChannelsUseSameAuthorizedIdempotentTerminalSelection()
    {
        await using var broker = Broker(); await using var listener = new LoopbackWebSelectionListener(Port(), NullLogger<LoopbackWebSelectionListener>.Instance); listener.Start();
        await using var endpoint = listener.Register(broker.Create(new(LookupKind.Employee, true, 42)), new("http://example.test"));
        using var client = LoopbackClient();
        using var accepted = await Post(client, endpoint, """{"version":1,"kind":"employee","ids":[2,1]}"""); Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
        var duplicate = await endpoint.SubmitEmbeddedAsync(endpoint.Session.Id, endpoint.Origin, endpoint.Capability, LookupKind.Employee, [2, 1], false, default);
        Assert.Null(duplicate.ErrorCode); Assert.Equal(WebSelectionState.Completed, duplicate.State);
        var conflict = await endpoint.SubmitEmbeddedAsync(endpoint.Session.Id, endpoint.Origin, endpoint.Capability, LookupKind.Employee, [1, 2], false, default);
        Assert.Equal("conflict", conflict.ErrorCode); Assert.Equal(new[] { 2, 1 }, (await endpoint.Session.WaitAsync(default)).Ids);
    }
    [Theory]
    [InlineData("http://other.test", true, HttpStatusCode.Forbidden)]
    [InlineData("http://example.test", false, HttpStatusCode.Unauthorized)]
    public async Task WrongOriginOrCapabilityCannotReachDirectoryValidation(string origin, bool validCapability, HttpStatusCode expected)
    {
        await using var broker = Broker(); await using var listener = new LoopbackWebSelectionListener(Port(), NullLogger<LoopbackWebSelectionListener>.Instance); listener.Start();
        await using var endpoint = listener.Register(broker.Create(new(LookupKind.Person, true, 1)), new("http://example.test"));
        using var client = LoopbackClient();
        using var response = await Post(client, endpoint, """{"version":1,"kind":"person","ids":[1]}""", origin: origin, capability: validCapability ? endpoint.Capability : new string('0', 64));
        Assert.Equal(expected, response.StatusCode); Assert.Equal(WebSelectionState.Pending, endpoint.Session.State);
        Assert.False(response.Headers.TryGetValues("Access-Control-Allow-Origin", out var values) && values.Contains("*"));
    }
    [Theory]
    [InlineData("{\"version\":1,\"version\":1,\"kind\":\"person\",\"ids\":[1]}")]
    [InlineData("{\"version\":2,\"kind\":\"person\",\"ids\":[1]}")]
    [InlineData("{\"version\":1,\"kind\":\"person\",\"ids\":[1],\"command\":\"run\"}")]
    [InlineData("{\"version\":1,\"kind\":\"person\",\"ids\":[1,1]}")]
    [InlineData("{\"version\":1,\"kind\":\"person\",\"ids\":[0]}")]
    public async Task InvalidPayloadNeverCompletesSession(string json)
    {
        await using var broker = Broker(); await using var listener = new LoopbackWebSelectionListener(Port(), NullLogger<LoopbackWebSelectionListener>.Instance); listener.Start();
        await using var endpoint = listener.Register(broker.Create(new(LookupKind.Person, true, 1)), new("http://example.test"));
        using var client = LoopbackClient();
        using var response = await Post(client, endpoint, json); Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode); Assert.Equal(WebSelectionState.Pending, endpoint.Session.State);
    }
    [Fact]
    public async Task UnknownIdIsDeniedAndOversizedBodyIsRejectedBeforeValidation()
    {
        await using var broker = Broker(); await using var listener = new LoopbackWebSelectionListener(Port(), NullLogger<LoopbackWebSelectionListener>.Instance); listener.Start();
        await using var endpoint = listener.Register(broker.Create(new(LookupKind.Person, true, 1)), new("http://example.test"));
        using var client = LoopbackClient();
        using var denied = await Post(client, endpoint, """{"version":1,"kind":"person","ids":[999]}"""); Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        using var oversized = await Post(client, endpoint, new string('x', 16385)); Assert.Equal(HttpStatusCode.RequestEntityTooLarge, oversized.StatusCode);
        Assert.Equal(WebSelectionState.Pending, endpoint.Session.State);
    }
    [Fact]
    public async Task CancellationAndOwnerShutdownInvalidateLateCallbacks()
    {
        await using var broker = Broker(); await using var listener = new LoopbackWebSelectionListener(Port(), NullLogger<LoopbackWebSelectionListener>.Instance); listener.Start();
        await using var endpoint = listener.Register(broker.Create(new(LookupKind.Person, true, 1)), new("http://example.test"));
        using var client = LoopbackClient();
        using var response = await Post(client, endpoint, "{\"version\":1}", route: "cancel"); Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var late = await endpoint.SubmitEmbeddedAsync(endpoint.Session.Id, endpoint.Origin, endpoint.Capability, LookupKind.Person, [1], false, default); Assert.Equal("session-ended", late.ErrorCode);
        await listener.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)); Assert.Equal(WebSelectionState.Cancelled, endpoint.Session.State);
    }
    [Fact]
    public async Task FiniteSessionExpiryAndCurrentDraftInvalidationCannotApplyOldResult()
    {
        await using var broker = Broker(); await using var expired = broker.Create(new(LookupKind.Person, true, 1), TimeSpan.FromMilliseconds(25));
        Assert.Equal(WebSelectionState.Expired, (await expired.WaitAsync(default)).State);
        await using var controller = new WebSelectionViewModel(broker); var opened = new TaskCompletionSource<WebSelectionSession>(TaskCreationOptions.RunContinuationsAsynchronously);
        bool applied = false; var operation = controller.RunAsync(new(LookupKind.Person, true, 2), (session, token) => { opened.SetResult(session); return Task.FromResult<IAsyncDisposable>(new Lease()); }, _ => applied = true);
        var session = await opened.Task; controller.Invalidate(); await session.SubmitAsync(LookupKind.Person, [1], default); await operation;
        Assert.False(applied); Assert.Equal(WebSelectionState.Cancelled, session.State);
    }
    [Fact]
    public async Task PrivateProtocolRetainsCyrillicAndRejectsNestedDuplicateProperties()
    {
        var command = new BrowserCommand(1, Guid.NewGuid(), BrowserCommandKind.Navigate, Address: "http://example.test/", Bootstrap:
            new(Guid.NewGuid(), "", new string('A', 64), "http://example.test", new("employee", true, new string('я', 4000), false, false)));
        using var stream = new MemoryStream(); await BrowserProtocol.WriteAsync(stream, command, default); Assert.True(stream.Length < BrowserProtocol.MaxBytes); stream.Position = 0;
        var decoded = await BrowserProtocol.ReadAsync<BrowserCommand>(stream, default); Assert.Equal(command.Bootstrap!.Intent!.Query, decoded!.Bootstrap!.Intent!.Query);
        using var duplicate = Frame("""{"Version":1,"Id":"00000000-0000-0000-0000-000000000001","Kind":0,"Bootstrap":{"SessionId":"00000000-0000-0000-0000-000000000001","Capability":"a","Capability":"b"}}""");
        await Assert.ThrowsAsync<InvalidDataException>(() => BrowserProtocol.ReadAsync<BrowserCommand>(duplicate, default));
    }
    [Theory]
    [InlineData(0)]
    [InlineData(16385)]
    [InlineData(-1)]
    public async Task PrivateProtocolRejectsInvalidLengthBeforePayloadAllocation(int size)
    {
        byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, size); using var stream = new MemoryStream(header);
        await Assert.ThrowsAsync<InvalidDataException>(() => BrowserProtocol.ReadAsync<BrowserCommand>(stream, default));
    }
    [Fact]
    public async Task PrivateProtocolPartialHeaderCannotBeMistakenForCleanEof()
    { using var stream = new MemoryStream([1, 0]); await Assert.ThrowsAsync<EndOfStreamException>(() => BrowserProtocol.ReadAsync<BrowserCommand>(stream, default)); }
    /// <summary>Regression for the actual selector workflow: full page paths/query never enter the strict origin-only listener contract.</summary>
    [Theory]
    [InlineData("http://example.test/selector")]
    [InlineData("http://example.test/select/employee?list=second")]
    public async Task DesktopRuntimeRegistersAllowedPageUsingOnlyItsOrigin(string page)
    {
        var configuration = new WebFormConfiguration(new HashSet<string>(["http://example.test"], StringComparer.Ordinal), null, Port());
        var validator = new SimulatedWebSelectionValidator([1, 2], [1, 2], (_, _) => Task.FromResult(true));
        await using var runtime = new DesktopWebSelectionRuntime(configuration, validator, NullLoggerFactory.Instance);
        Assert.True(await runtime.StartAsync());
        await using var endpoint = runtime.Register(runtime.Broker.Create(new(LookupKind.Employee, true, 1)), new(page));
        Assert.Equal("http://example.test", endpoint.Origin);
        var reply = await endpoint.SubmitEmbeddedAsync(endpoint.Session.Id, endpoint.Origin, endpoint.Capability, LookupKind.Employee, [2], false, default);
        Assert.Equal(WebSelectionState.Completed, reply.State);
        Assert.Equal(new[] { 2 }, (await endpoint.Session.WaitAsync(default)).Ids);
    }
    /// <summary>Canonicalization cannot turn an untrusted origin or credential-bearing URL into an accepted callback.</summary>
    [Theory]
    [InlineData("http://other.test/selector")]
    [InlineData("http://user:password@example.test/selector")]
    public async Task DesktopRuntimeRejectsUntrustedPageBeforeOriginCanonicalization(string page)
    {
        var configuration = new WebFormConfiguration(new HashSet<string>(["http://example.test"], StringComparer.Ordinal), null, Port());
        var validator = new SimulatedWebSelectionValidator([1], [1], (_, _) => Task.FromResult(true));
        await using var runtime = new DesktopWebSelectionRuntime(configuration, validator, NullLoggerFactory.Instance);
        Assert.True(await runtime.StartAsync());
        await using var session = runtime.Broker.Create(new(LookupKind.Employee, true, 1));
        Assert.Throws<ArgumentException>(() => runtime.Register(session, new(page)));
        Assert.Equal(WebSelectionState.Pending, session.State);
    }
    /// <summary>Owns a finite test client budget exceeding the adapter's five-second read/response phases.</summary>
    /// <remarks>The former three-second client could cancel a valid pending adapter operation on the loaded VM.
    /// Fifteen seconds cover both bounded phases and scheduling margin; protocol/security assertions are unchanged.</remarks>
    private static HttpClient LoopbackClient() => new(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(15) };
    private static int Port() { var socket = new TcpListener(IPAddress.Loopback, 0); socket.Start(); int port = ((IPEndPoint)socket.LocalEndpoint).Port; socket.Stop(); return port; }
    private static async Task<HttpResponseMessage> Post(HttpClient client, WebSelectionEndpoint endpoint, string json, string route = "result", string? origin = null, string? capability = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint.CallbackUri.AbsoluteUri + "/" + route));
        request.Headers.Add("Origin", origin ?? endpoint.Origin); request.Headers.Add("X-DocView-Session", capability ?? endpoint.Capability);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json"); return await client.SendAsync(request);
    }
    private static MemoryStream Frame(string value) { byte[] body = Encoding.UTF8.GetBytes(value); var stream = new MemoryStream(); byte[] header = new byte[4]; BinaryPrimitives.WriteInt32LittleEndian(header, body.Length); stream.Write(header); stream.Write(body); stream.Position = 0; return stream; }
    private sealed class Lease : IAsyncDisposable { public ValueTask DisposeAsync() => ValueTask.CompletedTask; }
}
