using DocView.Application;
using DocView.Browser.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Application-owned cookie-only selector sessions and directory reauthorization.</summary>
/// <remarks>No HTTP listener, port or URL ACL is needed. Desktop draft owners close their views/endpoints
/// before runtime shutdown. Each cookie reply belongs to one captured session and exact page origin.</remarks>
public sealed class DesktopWebSelectionRuntime : IAsyncDisposable
{
    private readonly IReadOnlySet<string> origins;
    private readonly ILogger logger;
    // Protects startup/shutdown publication; cancellation and native prefix operations never run inside this lock.
    private readonly object sync = new();
    private Task<bool>? startup;
    private Task? shutdown;
    private bool closed;
    private int available;
    private readonly Dictionary<Guid, WebSelectionEndpoint> cookieEndpoints = [];
    /// <summary>Borrowed bounded Application broker shared by HTTP and embedded stdio; callers never dispose it directly.</summary>
    public WebSelectionBroker Broker { get; }
    /// <summary>True once cookie-session registration is available; no production page readiness is implied.</summary>
    public bool IsAvailable => Volatile.Read(ref available) == 1;

    /// <summary>Creates a dormant transport and owns the supplied validator's broker; validator/logger factory remain borrowed.</summary>
    public DesktopWebSelectionRuntime(WebFormConfiguration configuration, IWebSelectionValidator validator, ILoggerFactory logging)
    {
        origins = new HashSet<string>(configuration.AllowedOrigins, StringComparer.Ordinal); logger = logging.CreateLogger<DesktopWebSelectionRuntime>();
        Broker = new(validator, logger: logging.CreateLogger<WebSelectionBroker>());
        // Legacy selectors answer through cookies/stdin only. HTTP.sys and a configured port are unnecessary.
    }
    /// <summary>Attempts startup once without blocking the UI; unavailable configuration/binding has an explicit false outcome.</summary>
    public async Task<bool> StartAsync(CancellationToken token = default)
    {
        Task<bool> owned;
        lock (sync) { ObjectDisposedException.ThrowIf(closed, this); owned = startup ??= Task.Run(StartCore); }
        return await owned.WaitAsync(token).ConfigureAwait(false);
    }
    private bool StartCore()
    {
        Volatile.Write(ref available, 1); logger.LogInformation("Legacy cookie selection transport ready; no HTTP listener"); return true;
    }
    /// <summary>Creates a capability only for a desktop-created pending session and explicitly allowed page address.</summary>
    /// <remarks>Caller owns/disposes endpoint on draft edits/close; registration canonicalizes the page to its HTTP(S) authority, never opens a browser or grants database authority.</remarks>
    public WebSelectionEndpoint Register(WebSelectionSession session, Uri origin)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (!IsAvailable) throw new InvalidOperationException("Web selection transport is unavailable.");
            if (!BrowserOrigins.AllowsNavigation(origin.AbsoluteUri, origins)) throw new ArgumentException("Web selection origin is not configured.", nameof(origin));
            if (cookieEndpoints.Count >= 16 || cookieEndpoints.ContainsKey(session.Id)) throw new InvalidOperationException("Too many or duplicate cookie endpoints.");
            var endpoint = new WebSelectionEndpoint(session, origin.GetLeftPart(UriPartial.Authority), ReleaseCookieEndpoint);
            cookieEndpoints.Add(session.Id, endpoint); return endpoint;
        }
    }
    private void ReleaseCookieEndpoint(WebSelectionEndpoint endpoint) { lock (sync) cookieEndpoints.Remove(endpoint.Session.Id); }
    /// <summary>Refuses endpoints, observes startup, drains listener/session work and closes the common broker once.</summary>
    public ValueTask DisposeAsync()
    {
        lock (sync) { closed = true; Volatile.Write(ref available, 0); return new(shutdown ??= Task.Run(ShutdownAsync)); }
    }
    private async Task ShutdownAsync()
    {
        Task<bool>? started; lock (sync) started = startup;
        try { if (started is not null) await started.ConfigureAwait(false); }
        finally
        {
            Volatile.Write(ref available, 0);
            try
            {
                WebSelectionEndpoint[] endpoints; lock (sync) endpoints = cookieEndpoints.Values.ToArray();
                foreach (var endpoint in endpoints) await endpoint.DisposeAsync().ConfigureAwait(false);
            }
            finally { await Broker.DisposeAsync().ConfigureAwait(false); }
        }
    }
}
