using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходные AppEnvironment.ShowHelpString и URLsDALC.HelpURL, отдельные от ChangesURL.</summary>
/// <remarks>The existing read-only browser surface accepts an IStartupNewsReader. This explicit adapter
/// preserves its constructor and owned browser checks while selecting the original HelpURL code1.
/// It never falls back to ChangesURL, a guessed address or another database role.</remarks>
public sealed class SqlLegacyHelpReader(IDatabaseExecutor documents) : IStartupNewsReader
{
    /// <summary>Предоставляет исходную страницу справки совместимому потребителю адреса только для чтения.</summary>
    public async Task<string?> ReadChangesAddressAsync(CancellationToken token) =>
        (await documents.QueryAsync<string>("LegacyHelp.HelpUrl", """
            SELECT URL
            FROM URLs
            WHERE КодURL = 1
            """, null, token)
            .ConfigureAwait(false)).SingleOrDefault()?.Trim();
}
