using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный URLsDALC.DocumentUrl, код 15, через общий исполнитель SQL и правила времени ожидания.</summary>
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
