using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Source AppEnvironment.ShowHelpFirstTimeString, using its original Documents role/table/key.</summary>
public sealed class SqlStartupNewsReader(IDatabaseExecutor documents) : IStartupNewsReader
{
    /// <inheritdoc />
    public async Task<string?> ReadChangesAddressAsync(CancellationToken token) =>
        (await documents.QueryAsync<string>("StartupNews.ChangesUrl","""
            SELECT URL
            FROM URLs
            WHERE КодURL = 2
            """,null,token).ConfigureAwait(false)).SingleOrDefault()?.Trim();
}
