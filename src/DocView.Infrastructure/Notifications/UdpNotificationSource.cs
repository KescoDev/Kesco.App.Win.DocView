using System.Net;
using System.Net.Sockets;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Receives invalidation hints on an explicitly bound IPv4 endpoint using cancellable socket I/O.</summary>
/// <remarks>
/// The session owns this socket and its RunAsync task; no SQL registration or firewall changes occur here.
/// Only packets from the configured SQL/simulator IP are accepted (an IP filter is not authentication).
/// One datagram buffer is live at a time; accepted hints must be published synchronously into the bounded queue.
/// The callback must not perform database/UI work. Transport faults propagate to the owner; no hidden retry occurs.
/// </remarks>
public sealed class UdpNotificationSource : INotificationReceiver
{
    private readonly UdpClient client;
    private readonly IPAddress sender;
    private readonly ILogger<UdpNotificationSource> logger;
    private readonly CancellationTokenSource lifetime = new();
    // Protects single-run ownership against a concurrent shutdown request.
    private readonly object gate = new();
    private Task? running, disposal;
    private long accepted, rejected;
    private bool stopped;

    /// <summary>Binds a caller-selected address/port; port zero is useful only for isolated simulator tests.</summary>
    public UdpNotificationSource(IPEndPoint local, IPAddress allowedSender, ILogger<UdpNotificationSource> logger)
    {
        ArgumentNullException.ThrowIfNull(local); ArgumentNullException.ThrowIfNull(allowedSender);
        if (local.AddressFamily != AddressFamily.InterNetwork || allowedSender.AddressFamily != AddressFamily.InterNetwork)
            throw new ArgumentException("Legacy notification endpoints require IPv4.");
        this.logger = logger ?? throw new ArgumentNullException(nameof(logger)); sender = allowedSender;
        client = new UdpClient(AddressFamily.InterNetwork);
        try { client.ExclusiveAddressUse = true; client.Client.Bind(local); }
        catch { client.Dispose(); throw; }
        LocalEndpoint = (IPEndPoint)client.Client.LocalEndPoint!;
    }

    /// <summary>Bound endpoint to use for explicit registration or loopback simulator delivery.</summary>
    public IPEndPoint LocalEndpoint { get; }
    /// <inheritdoc />
    public NotificationEndpoint Endpoint => new(LocalEndpoint.Address.ToString(), LocalEndpoint.Port);
    /// <summary>Successfully parsed packets, including duplicates; contains no business data.</summary>
    public long Accepted => Interlocked.Read(ref accepted);
    /// <summary>Malformed, unsupported or wrong-sender packets ignored by the transport.</summary>
    public long Rejected => Interlocked.Read(ref rejected);

    /// <summary>Starts the sole receive loop; cancellation ends it normally. Owner must await the returned task.</summary>
    public Task RunAsync(Action<DatabaseNotification> publish, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publish);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(stopped, this);
            if (running is not null) throw new InvalidOperationException("Notification source already started.");
            return running = ReceiveAsync(publish, cancellationToken);
        }
    }

    private async Task ReceiveAsync(Action<DatabaseNotification> publish, CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token, cancellationToken);
        try
        {
            while (true)
            {
                var packet = await client.ReceiveAsync(linked.Token).ConfigureAwait(false);
                if (!packet.RemoteEndPoint.Address.Equals(sender) || !LegacyNotificationParser.TryParse(packet.Buffer, out var notification))
                { Interlocked.Increment(ref rejected); continue; }
                Interlocked.Increment(ref accepted); publish(notification!);
            }
        }
        catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        finally { logger.LogInformation("UDP notification receiver stopped: accepted={Accepted}, rejected={Rejected}", Accepted, Rejected); }
    }

    /// <summary>Cancels receive, observes its outcome, and always releases the owned socket.</summary>
    public ValueTask DisposeAsync() { lock (gate) return new(disposal ??= DisposeCoreAsync()); }
    private async Task DisposeCoreAsync()
    {
        stopped = true;
        try { await lifetime.CancelAsync().ConfigureAwait(false); if (running is not null) await running.ConfigureAwait(false); }
        finally { client.Dispose(); lifetime.Dispose(); }
    }
}
