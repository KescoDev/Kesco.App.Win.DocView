using System.Net;
using System.Net.Sockets;

namespace DocView.Application;

/// <summary>Canonical IPv4 endpoint exclusively owned by a notification receiver until subscription cleanup finishes.</summary>
public sealed record NotificationEndpoint
{
    /// <summary>Numeric address written to the legacy varchar(15) registration field; never DNS-resolved by persistence.</summary>
    public string Address { get; }
    /// <summary>Bound receiver port; zero is not a publishable endpoint.</summary>
    public int Port { get; }
    /// <summary>Validates the existing IPv4 storage contract before provider calls.</summary>
    public NotificationEndpoint(string address, int port)
    {
        if (!IPAddress.TryParse(address, out var ip) || ip.AddressFamily != AddressFamily.InterNetwork
            || ip.GetAddressBytes()[0] is 0 or >= 224 || ip.ToString() != address)
            throw new ArgumentException("A canonical unicast IPv4 address is required.", nameof(address));
        if (port is < 1 or > 65535) throw new ArgumentOutOfRangeException(nameof(port));
        Address = address; Port = port;
    }
}

/// <summary>Original condition11 employee, condition12 numeric fax folder, or condition14 document.</summary>
public sealed record NotificationSubscription
{
    /// <summary>Receiver-owned endpoint; callers must keep the socket bound until RemoveAsync has been attempted.</summary>
    public NotificationEndpoint Endpoint { get; }
    /// <summary>Original numeric routing condition; image-replication subscriptions remain a separate capability.</summary>
    public int Condition { get; }
    /// <summary>Real employee ID for11, numeric fax folder for12, document ID for14; persistence rechecks authorization.</summary>
    public int Parameter { get; }
    /// <summary>Captures a supported immutable registration request.</summary>
    public NotificationSubscription(NotificationEndpoint endpoint, int condition, int parameter)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        if (condition is not (11 or 12 or 14)) throw new ArgumentOutOfRangeException(nameof(condition));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(parameter);
        Endpoint = endpoint; Condition = condition; Parameter = parameter;
    }
}

/// <summary>Current real operator and explicit server notification capability; simulation reports its own capability.</summary>
public sealed record NotificationSubscriptionContext(int EmployeeId, bool HasSender);

/// <summary>Database-neutral registration port; concrete providers use the shared execution assembly.</summary>
public interface INotificationSubscriptionStore
{
    /// <summary>Reads the authenticated real operator and sender availability without registering anything; null means no unique operator.</summary>
    Task<NotificationSubscriptionContext?> GetContextAsync(CancellationToken cancellationToken);
    /// <summary>Atomically registers or renews trust=3. NewSession replaces stale endpoint data once; later calls update or recreate a missing row.</summary>
    /// <remarks>Insertion for condition 14 preserves the original document-usage trigger. Renewal does not count another opening.
    /// False means authorization was refused before writes. Exceptions may leave an unknown commit; do not repeat NewSession automatically.</remarks>
    Task<bool> EnsureAsync(NotificationSubscription subscription, bool newSession, CancellationToken cancellationToken);
    /// <summary>Deletes only the matching endpoint/condition/parameter, even if document access was revoked; never deletes all client registrations.</summary>
    Task RemoveAsync(NotificationSubscription subscription, CancellationToken cancellationToken);
}

/// <summary>Owned receive socket behind a transport-neutral port; callbacks only enqueue work.</summary>
public interface INotificationReceiver : IAsyncDisposable
{
    /// <summary>Bound endpoint for SQL registration; remains reserved until disposal.</summary>
    NotificationEndpoint Endpoint { get; }
    /// <summary>Runs one cancellable receive loop. Owner observes this task and must not execute database work in publish.</summary>
    Task RunAsync(Action<DatabaseNotification> publish, CancellationToken cancellationToken);
}

/// <summary>Creates exclusive receivers; Application sessions call this on their background queue, never WPF's dispatcher.</summary>
public interface INotificationReceiverFactory
{
    /// <summary>Transfers ownership of a bound receiver to the caller. Exhaustion/bind failures are observable and not silently retried.</summary>
    INotificationReceiver Create();
}

/// <summary>Sanitized subscription failure; database credentials/SQL/driver messages never cross this boundary.</summary>
public sealed class NotificationSubscriptionException(string operationId) : Exception("Notification registration failed.")
{
    /// <summary>Correlation ID of the original logged database operation.</summary>
    public string OperationId { get; } = operationId;
}
