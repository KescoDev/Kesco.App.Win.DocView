using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Data.SqlClient;

namespace DocView.DataAccess;

/// <summary>Asynchronous equivalent of DocumentDALC.TestConnection and AppEnvironment's wsid assignment.</summary>
/// <remarks>The SQL probe remains open during interface/TCP inspection. No business query is executed.
/// Legacy first-gateway, IPv4, established TCP/1433 and retained-first-address semantics are intentional.
/// Connection strings and addresses are never logged. Cancellation propagates; ordinary probe failures
/// return false as in legacy. Native TCP enumeration uses the managed OS adapter instead of the legacy
/// byte parser, which truncated the table's entry count to a single byte.</remarks>
internal static class SqlClientWorkstation
{
    internal readonly record struct Address(IPAddress Value, IPAddress Mask);
    internal sealed record Adapter(bool Up, IPAddress[] Gateways, Address[] Addresses);
    internal readonly record struct TcpRow(TcpState State, IPEndPoint Local, IPEndPoint Remote);
    internal readonly record struct Result(bool Connected, string? IpAddress);

    internal static async Task<Result> TestConnectionAsync(string connectionString, CancellationToken token, Action<Exception>? failure = null)
    {
        string? address = null;
        using var databaseActivity = await DocView.Application.DatabaseActivity.EnterAsync().ConfigureAwait(false);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            await using var connection = new SqlConnection(connectionString);
            await connection.OpenAsync(deadline.Token).ConfigureAwait(false);
            // OS enumeration is synchronous; run it off the UI thread and await its owner to completion.
            var selection = await Task.Run(() => SelectInterfaces(ReadInterfaces()), deadline.Token).ConfigureAwait(false);
            address = selection.Address;
            if (!selection.Ambiguous) return new(true, address);
            var rows = await Task.Run(() => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections()
                .Where(row => row.LocalEndPoint.AddressFamily == AddressFamily.InterNetwork)
                .Select(row => new TcpRow(row.State, row.LocalEndPoint, row.RemoteEndPoint)).ToArray(), deadline.Token).ConfigureAwait(false);
            var host = await Dns.GetHostEntryAsync(connection.DataSource, deadline.Token).ConfigureAwait(false);
            address = SelectTcp(address, rows, host.AddressList);
            deadline.Token.ThrowIfCancellationRequested();
            return new(true, address);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (Exception error) when (error is SqlException or SocketException or NetworkInformationException
            or ArgumentException or InvalidOperationException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            try { failure?.Invoke(error); } catch { }
            return new(false, address);
        }
    }

    /// <summary>Applies wsid only for a successful probe with a discovered address, exactly as AppEnvironment.</summary>
    internal static string Apply(string connectionString, Result result)
    {
        if (!result.Connected || string.IsNullOrEmpty(result.IpAddress)) return connectionString;
        var builder = new SqlConnectionStringBuilder(connectionString) { WorkstationID = result.IpAddress };
        return builder.ConnectionString;
    }

    private static Adapter[] ReadInterfaces() => NetworkInterface.GetAllNetworkInterfaces().Select(adapter =>
    {
        if (adapter.OperationalStatus != OperationalStatus.Up) return new Adapter(false, [], []);
        var properties = adapter.GetIPProperties();
        return new Adapter(true, properties.GatewayAddresses.Select(gateway => gateway.Address).ToArray(),
            properties.UnicastAddresses.Where(address => address.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(address => new Address(address.Address, address.IPv4Mask)).ToArray());
    }).ToArray();

    internal static (string? Address, bool Ambiguous) SelectInterfaces(IEnumerable<Adapter> adapters)
    {
        string? address = null;
        foreach (var adapter in adapters)
        {
            if (!adapter.Up) continue;
            var gateway = adapter.Gateways.FirstOrDefault(value => value.AddressFamily == AddressFamily.InterNetwork);
            if (gateway is null) continue;
            var matches = adapter.Addresses.Where(value => value.Value.AddressFamily == AddressFamily.InterNetwork
                && !IPAddress.IsLoopback(value.Value) && SameSubnet(value.Value, gateway, value.Mask)).ToArray();
            if (matches.Length > 1) return (address, true);
            if (matches.Length == 1)
            {
                if (address is not null) return (address, true);
                address = matches[0].Value.ToString();
            }
        }
        return (address, false);
    }

    internal static string? SelectTcp(string? initial, IEnumerable<TcpRow> rows, IReadOnlyList<IPAddress> serverAddresses)
        => rows.FirstOrDefault(row => row.State == TcpState.Established && row.Remote.Port == 1433
            && serverAddresses.Contains(row.Remote.Address)).Local?.Address.ToString() ?? initial;

    private static bool SameSubnet(IPAddress address, IPAddress gateway, IPAddress mask)
    {
        var a = address.GetAddressBytes(); var g = gateway.GetAddressBytes(); var m = mask.GetAddressBytes();
        for (var index = 0; index < 4; index++)
            if ((a[index] & m[index]) != (g[index] & m[index])) return false;
        return true;
    }
}
