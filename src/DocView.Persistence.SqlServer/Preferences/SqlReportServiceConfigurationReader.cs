using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Прежний DocumentEnvironment.ReportingServiceURLString и URLsDALC.URLsCode.ReportingServiceURL, код 12.</summary>
public sealed class SqlReportServiceConfigurationReader(IDatabaseExecutor documents) : IReportServiceConfigurationReader
{
    /// <inheritdoc />
    public async Task<string?> ReadReportingServiceUrlAsync(CancellationToken token) =>
        (await documents.QueryAsync<string>("ElectronicFormPrint.ReportingServiceUrl", """
            SELECT URL
            FROM URLs
            WHERE КодURL = 12
            """, null, token).ConfigureAwait(false)).SingleOrDefault()?.Trim();
}
