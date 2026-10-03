using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>B12 image-specific chooser using the existing stamp ACL function rather than the unrestricted lookup table.</summary>
/// <remarks>SQL2008R2-compatible parameterized read; no DDL or transaction mutation. DataAccess owns readers/
/// connections, deadline/cancellation is caller-owned. Exact-origin and image membership guards precede the
/// original function, which derives actor, substitution/type/person/approval rules on the server. Only metadata
/// crosses the process boundary: the legacy TVF may itself materialize image LOBs on SQL Server. Final insertion
/// must recheck permissions in the existing signature trigger; this list is not a durable write capability.</remarks>
public sealed class SqlDocumentStampCatalogReader(IDatabaseExecutor database) : IDocumentStampCatalogReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope.ImageId is not > 0) throw new ArgumentException("A stored image is required.", nameof(scope));
        var values = SqlDocumentPropertyStore.Parameters(scope.Origin, scope.DocumentId, out var prelude, out var filter);
        values["ImageId"] = scope.ImageId; values["Limit"] = DocumentStampCatalogService.MaximumDefinitions + 1;
        var sql = DocumentPropertySql.Actor + prelude + $"""
            IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;
            IF NOT EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов
              WHERE КодИзображенияДокумента=@ImageId AND КодДокумента=@DocumentId) RETURN;
            IF ({DocumentPropertySql.Allowed(scope.Origin)})<>127 RETURN;
            SELECT TOP(@Limit) КодШтампа AS Id,Штамп AS Caption,МожноСтавить AS CanPlace,
              ТребуютсяПодписи AS RequiredSignatures,CONVERT(bigint,DATALENGTH(Изображение)) AS ImageBytes
            FROM dbo.fn_ПраваНаУстановкуШтампов(@ImageId) ORDER BY КодШтампа;
            """;
        try { return await database.QueryAsync<DocumentStampDefinition>("Stamp.Definitions", sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), false); }
    }
}
