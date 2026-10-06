using DocView.Application;
using DocView.Browser.Contracts;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Application-owned lifecycle of the common selection broker and optional loopback HTTP transport.</summary>
/// <remarks>Composition supplies the current directory validator and explicit high port/origins. Missing port
/// leaves selectors unavailable on the stand, without inventing production URLs or choosing a conflicting port.
/// Local HTTP.sys prefix registration is synchronous in HttpListener; it runs on one owned startup Task off the
/// Dispatcher. Caller cancellation stops its wait, not that native registration; shutdown observes it before
/// disposing listener/broker. No URL ACL/firewall change, polling, hidden retry or arbitrary-origin bootstrap.
/// Desktop draft owners must close their selector Views/endpoints before this application runtime is disposed.</remarks>
public sealed class DesktopWebSelectionRuntime : IAsyncDisposable
{
    private readonly LoopbackWebSelectionListener? listener;
    private readonly IReadOnlySet<string> origins;
    private readonly ILogger logger;
    // Protects startup/shutdown publication; cancellation and native prefix operations never run inside this lock.
    private readonly object sync = new();
    private Task<bool>? startup;
    private Task? shutdown;
    private bool closed;
    private int available;
    /// <summary>Borrowed bounded Application broker shared by HTTP and embedded stdio; callers never dispose it directly.</summary>
    public WebSelectionBroker Broker { get; }
    /// <summary>True only after a configured loopback prefix successfully binds; no production page readiness is implied.</summary>
    public bool IsAvailable => Volatile.Read(ref available) == 1;

    /// <summary>Creates a dormant transport and owns the supplied validator's broker; validator/logger factory remain borrowed.</summary>
    public DesktopWebSelectionRuntime(WebFormConfiguration configuration, IWebSelectionValidator validator, ILoggerFactory logging)
    {
        origins = new HashSet<string>(configuration.AllowedOrigins, StringComparer.Ordinal); logger = logging.CreateLogger<DesktopWebSelectionRuntime>();
        Broker = new(validator, logger: logging.CreateLogger<WebSelectionBroker>());
        if (configuration.SelectionPort is { } port) listener = new(port, logging.CreateLogger<LoopbackWebSelectionListener>());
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
        if (listener is null) { logger.LogInformation("Web selection listener deferred: no configured port"); return false; }
        try { listener.Start(); Volatile.Write(ref available, 1); logger.LogInformation("Web selection loopback listener started"); return true; }
        catch (Exception error) { logger.LogWarning("Web selection listener unavailable: {ExceptionType}", error.GetType().Name); return false; }
    }
    /// <summary>Creates a capability only for a desktop-created pending session and explicitly allowed page address.</summary>
    /// <remarks>Caller owns/disposes endpoint on draft edits/close; registration canonicalizes the page to its HTTP(S) authority, never opens a browser or grants database authority.</remarks>
    public WebSelectionEndpoint Register(WebSelectionSession session, Uri origin)
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(closed, this);
            if (!IsAvailable || listener is null) throw new InvalidOperationException("Web selection transport is unavailable.");
            if (!BrowserOrigins.Allows(origin.AbsoluteUri, origins)) throw new ArgumentException("Web selection origin is not configured.", nameof(origin));
            return listener.Register(session, new Uri(origin.GetLeftPart(UriPartial.Authority)));
        }
    }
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
            try { if (listener is not null) await listener.DisposeAsync().ConfigureAwait(false); }
            finally { await Broker.DisposeAsync().ConfigureAwait(false); }
        }
    }
}
