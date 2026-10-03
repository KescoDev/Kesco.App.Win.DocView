using System.Net;
using System.Net.Sockets;
using DocView.Application;
using Microsoft.Extensions.Logging;

namespace DocView.Infrastructure;

/// <summary>Reserves a production receiver in the legacy port range on an explicitly configured local IPv4 address.</summary>
/// <remarks>No DNS probing, firewall change or guessed network interface. Called by the subscription session's
/// background consumer. Socket ownership transfers to the session; occupied/OS-reserved ports advance within the bounded range.</remarks>
public sealed class UdpNotificationReceiverFactory(IPAddress local, IPAddress server, ILogger<UdpNotificationSource> logger) : INotificationReceiverFactory
{
    /// <inheritdoc />
    public INotificationReceiver Create()
    {
        if (local.AddressFamily != AddressFamily.InterNetwork || server.AddressFamily != AddressFamily.InterNetwork
            || local.Equals(IPAddress.Any) || server.Equals(IPAddress.Any)) throw new ArgumentException("Explicit IPv4 notification addresses are required.");
        for (int port = 10300; port < 11300; port++)
        {
            try { return new UdpNotificationSource(new(local, port), server, logger); }
            catch (SocketException error) when (error.SocketErrorCode is SocketError.AddressAlreadyInUse or SocketError.AccessDenied) { }
        }
        throw new IOException("No notification port is available in the configured range.");
    }
}
