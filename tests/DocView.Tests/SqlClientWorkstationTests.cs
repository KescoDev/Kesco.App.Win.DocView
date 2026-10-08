using System.Net;
using System.Net.NetworkInformation;
using DocView.DataAccess;
using Microsoft.Data.SqlClient;
using Xunit;

namespace DocView.Tests;

public sealed class SqlClientWorkstationTests
{
    private static SqlClientWorkstation.Adapter Adapter(params string[] addresses)
        => new(true, [IPAddress.Parse("10.20.30.1")], addresses.Select(address =>
            new SqlClientWorkstation.Address(IPAddress.Parse(address), IPAddress.Parse("255.255.255.0"))).ToArray());

    [Fact]
    public void SingleInterfaceUsesFirstIpv4GatewayAndMatchingAddress()
    {
        var result = SqlClientWorkstation.SelectInterfaces([Adapter("10.20.30.40", "192.168.1.2")]);
        Assert.Equal("10.20.30.40", result.Address);
        Assert.False(result.Ambiguous);
        var firstGateway = Adapter("10.20.30.40") with { Gateways = [IPAddress.IPv6Loopback, IPAddress.Parse("192.168.1.1"), IPAddress.Parse("10.20.30.1")] };
        Assert.Null(SqlClientWorkstation.SelectInterfaces([firstGateway]).Address);
    }

    [Fact]
    public void SecondMatchingAdapterRetainsFirstAddressAndRequiresTcpLookup()
    {
        var result = SqlClientWorkstation.SelectInterfaces([Adapter("10.20.30.40"), Adapter("10.20.30.41")]);
        Assert.Equal("10.20.30.40", result.Address);
        Assert.True(result.Ambiguous);
        Assert.Equal(result.Address, SqlClientWorkstation.SelectTcp(result.Address, [], []));
    }

    [Fact]
    public void MultipleMatchesOnFirstAdapterRequireTcpWithoutInventingInitialAddress()
    {
        var result = SqlClientWorkstation.SelectInterfaces([Adapter("10.20.30.40", "10.20.30.41")]);
        Assert.Null(result.Address);
        Assert.True(result.Ambiguous);
    }

    [Fact]
    public void NoMatchingAddressPreservesSuccessfulConnectionWithoutWsid()
    {
        var result = SqlClientWorkstation.SelectInterfaces([Adapter("127.0.0.1"), Adapter("10.20.30.40") with { Up = false }]);
        Assert.Null(result.Address);
        Assert.False(result.Ambiguous);
        const string original = "Data Source=localhost;Initial Catalog=Документы;Integrated Security=true";
        Assert.Equal(original, SqlClientWorkstation.Apply(original, new(true, null)));
        Assert.Equal(original, SqlClientWorkstation.Apply(original, new(false, "10.20.30.40")));
    }

    [Fact]
    public void TcpFallbackUsesEstablished1433AndResolvedServerAddress()
    {
        var server = IPAddress.Parse("10.20.30.10");
        SqlClientWorkstation.TcpRow Row(string local, int port, TcpState state, IPAddress? remote = null)
            => new(state, new(IPAddress.Parse(local), 50000), new(remote ?? server, port));
        SqlClientWorkstation.TcpRow[] rows =
        [
            Row("10.20.30.41", 1433, TcpState.Listen),
            Row("10.20.30.42", 1434, TcpState.Established),
            Row("10.20.30.43", 1433, TcpState.Established, IPAddress.Parse("10.20.30.11")),
            Row("10.20.30.44", 1433, TcpState.Established),
            Row("10.20.30.45", 1433, TcpState.Established)
        ];
        Assert.Equal("10.20.30.44", SqlClientWorkstation.SelectTcp("10.20.30.40", rows, [server]));
    }

    [Fact]
    public void SuccessfulProbeAssignsWsidAndPreservesDatabaseAuthentication()
    {
        var original = new SqlConnectionStringBuilder
        { DataSource = "localhost", InitialCatalog = "Документы", IntegratedSecurity = true, WorkstationID = "old" };
        var parsed = new SqlConnectionStringBuilder(SqlClientWorkstation.Apply(original.ConnectionString, new(true, "10.20.30.40")));
        Assert.Equal("10.20.30.40", parsed["wsid"]);
        Assert.Equal("Документы", parsed.InitialCatalog);
        Assert.True(parsed.IntegratedSecurity);
    }
}