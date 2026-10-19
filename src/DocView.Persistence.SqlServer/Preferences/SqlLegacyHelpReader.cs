using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Original AppEnvironment.ShowHelpString/URLsDALC.HelpURL, separate from ChangesURL.</summary>
/// <remarks>The existing read-only browser surface accepts an IStartupNewsReader. This explicit adapter
/// preserves its constructor and owned browser checks while selecting the original HelpURL code1.
/// It never falls back to ChangesURL, a guessed address or another database role.</remarks>
public sealed class SqlLegacyHelpReader(IDatabaseExecutor documents) : IStartupNewsReader
{
    /// <summary>Provides the source Help page to the compatible read-only address consumer.</summary>
    public async Task<string?> ReadChangesAddressAsync(CancellationToken token) =>
        (await documents.QueryAsync<string>("LegacyHelp.HelpUrl", """
            SELECT URL
            FROM URLs
            WHERE КодURL = 1
            """, null, token)
            .ConfigureAwait(false)).SingleOrDefault()?.Trim();
}
