using System.Net;
using System.Net.NetworkInformation;
using System.Text.Json;
using DocView.DataAccess;
using Microsoft.Extensions.Logging.Abstractions;

// Read-only stand proof; never print connection strings, SQL results, addresses or exception messages.
using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(35));
try
{
    var database = SqlStandConfiguration.CreateExecutor(NullLogger<SqlDatabaseExecutor>.Instance);
    var rows = await database.QueryAsync<HostRow>("WorkstationContractProof",
        """
            SELECT CAST (HOST_NAME () AS nvarchar (128)) AS Workstation
            """, null, deadline.Token);
    var hostIsLocalIpv4 = rows.Count == 1 && IPAddress.TryParse(rows[0].Workstation, out var host)
        && host.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
        && NetworkInterface.GetAllNetworkInterfaces().Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses).Any(address => address.Address.Equals(host));
    var ip = await database.QueryAsync<GetIpRow>("MasterClientIpContractProof",
        """
            DECLARE @Addresses varchar (160),
            @Code int;
            EXEC @Code = master.dbo.sp_GetIP @Addresses OUTPUT;
            SELECT @Code AS ReturnCode,
            CAST (CASE WHEN LEN (@Addresses) > 0 THEN 1
                ELSE 0
                END AS bit) AS HasAddress;
            """,
        null, deadline.Token);
    var masterSucceeded = ip.Count == 1 && ip[0].ReturnCode == 0 && ip[0].HasAddress;
    Console.WriteLine(JsonSerializer.Serialize(new { HostIsLocalIpv4 = hostIsLocalIpv4, MasterGetIpSucceeded = masterSucceeded, Success = hostIsLocalIpv4 && masterSucceeded }));
    return hostIsLocalIpv4 && masterSucceeded ? 0 : 1;
}
catch (Exception error)
{
    Console.WriteLine(JsonSerializer.Serialize(new { Success = false, FailureType = error.GetType().Name }));
    return 1;
}

internal sealed record HostRow(string Workstation);
internal sealed record GetIpRow(int ReturnCode, bool HasAddress);
