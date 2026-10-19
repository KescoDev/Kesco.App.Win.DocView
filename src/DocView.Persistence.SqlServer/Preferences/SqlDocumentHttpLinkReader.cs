using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Original URLsDALC.DocumentUrl (15), through the common SQL executor and timeout policy.</summary>
public sealed class SqlDocumentHttpLinkReader(IDatabaseExecutor documents) : IDocumentHttpLinkReader
{
    /// <inheritdoc />
    public async Task<string?> ReadTemplateAsync(CancellationToken token) =>
        (await documents.QueryAsync<string>("DocumentLink.HttpTemplate", """
            SELECT URL
            FROM URLs
            WHERE КодURL = 15
            """, null, token).ConfigureAwait(false)).SingleOrDefault()?.Trim();
}
