using System.Data;
using DocView.DataAccess;
using DocView.Persistence.SqlServer;

namespace DocView.Tests.DesktopIntegration;

public sealed class ReportConfigurationSourceTests
{
    [Fact]
    public async Task ReportingEndpointUsesOriginalDocumentsUrlIdentityWithNoInventedFallback()
    {
        var database = new Source(); var reader = new SqlReportServiceConfigurationReader(database);
        Assert.Equal("https://reports.example.test/ReportExecution2005.asmx", await reader.ReadReportingServiceUrlAsync(default));
        Assert.Equal("""
            SELECT URL
            FROM URLs
            WHERE КодURL = 12
            """, database.Sql);
        Assert.Equal("ElectronicFormPrint.ReportingServiceUrl", database.Operation);
        database.Values = []; Assert.Null(await reader.ReadReportingServiceUrlAsync(default));
        database.Values = ["https://one.example.test", "https://two.example.test"];
        await Assert.ThrowsAsync<InvalidOperationException>(() => reader.ReadReportingServiceUrlAsync(default));
    }
    private sealed class Source : IDatabaseExecutor
    {
        internal string Sql = "", Operation = "";
        internal string[] Values = [" https://reports.example.test/ReportExecution2005.asmx "];
        public Task<IReadOnlyList<T>> QueryAsync<T>(string operation, string sql, object? parameters, CancellationToken token, CommandType commandType = CommandType.Text)
        {
            token.ThrowIfCancellationRequested(); Assert.Null(parameters); Assert.Equal(CommandType.Text, commandType);
            Sql = sql; Operation = operation; return Task.FromResult<IReadOnlyList<T>>(Values.Select(value => (T)(object)value).ToArray());
        }
    }
}
