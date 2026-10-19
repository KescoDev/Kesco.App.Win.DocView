using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Выбор конкретного изображения через существующую функцию доступа штампов, а не неограниченную таблицу поиска.</summary>
/// <remarks>SQL2008R2-compatible parameterized read; no DDL or transaction mutation. DataAccess owns readers/
/// connections, deadline/cancellation is caller-owned. Exact-origin and image membership guards precede the
/// original function, which derives actor, substitution/type/person/approval rules on the server. Chooser reads
/// transfer metadata only; one explicit selected appearance is capped at 8 MiB. The legacy TVF may itself
/// materialize image LOBs on SQL Server. Final insertion
/// must recheck permissions in the existing signature trigger; this list is not a durable write capability.</remarks>
public sealed class SqlDocumentStampCatalogReader(IDatabaseExecutor database) : IDocumentStampCatalogReader
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<DocumentStampDefinition>> ReadDefinitionsAsync(DocumentSignatureScope scope, CancellationToken token)
    {
        var values = Parameters(scope, out var guard); values["Limit"] = DocumentStampCatalogService.MaximumDefinitions + 1;
        var sql = guard + """
            SELECT TOP (@Limit) КодШтампа AS Id,
            Штамп AS Caption,
            МожноСтавить AS CanPlace,
            ТребуютсяПодписи AS RequiredSignatures,
            CONVERT (bigint, DATALENGTH (Изображение)) AS ImageBytes
            FROM dbo.fn_ПраваНаУстановкуШтампов (@ImageId)
            ORDER BY КодШтампа;
            """;
        try { return await database.QueryAsync<DocumentStampDefinition>("Stamp.Definitions", sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), false); }
    }

    /// <inheritdoc />
    public async Task<DocumentStampAppearanceSource?> ReadAppearanceAsync(DocumentSignatureScope scope, int stampId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(stampId);
        var values = Parameters(scope, out var guard); values["StampId"] = stampId;
        values["MaximumBytes"] = DocumentStampCatalogService.MaximumAppearanceBytes;
        var sql = guard + """
            SELECT TOP (2) КодШтампа AS Id,
            Штамп AS Caption,
            МожноСтавить AS CanPlace,
            ТребуютсяПодписи AS RequiredSignatures,
            CONVERT (bigint, DATALENGTH (Изображение)) AS ImageBytes,
            CASE WHEN МожноСтавить = 1
            AND DATALENGTH (Изображение) BETWEEN 1
            AND @MaximumBytes THEN CONVERT (varbinary (max), Изображение)
            ELSE NULL
            END AS Encoded
            FROM dbo.fn_ПраваНаУстановкуШтампов (@ImageId)
            WHERE КодШтампа = @StampId;
            """;
        try
        {
            var rows = await database.QueryAsync<AppearanceRow>("Stamp.Appearance", sql, values, token).ConfigureAwait(false);
            var row = rows.SingleOrDefault();
            return row is null ? null : new(new(row.Id, row.Caption, row.CanPlace, row.RequiredSignatures, row.ImageBytes), row.Encoded);
        }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), false); }
    }

    /// <summary>Разделяет проверки точного источника для метаданных и закрытых байтов; одного переданного идентификатора изображения недостаточно.</summary>
    private static Dictionary<string, object?> Parameters(DocumentSignatureScope scope, out string guard)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (scope.ImageId is not > 0) throw new ArgumentException("A stored image is required.", nameof(scope));
        var values = SqlDocumentPropertyStore.Parameters(scope.Origin, scope.DocumentId, out var prelude, out var filter);
        values["ImageId"] = scope.ImageId;
        guard = DocumentPropertySql.Actor + prelude + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @DocumentId
                AND ({{filter}}))
            RETURN;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwИзображенияДокументов
                WHERE КодИзображенияДокумента = @ImageId
                AND КодДокумента = @DocumentId)
            RETURN;
            IF ({{DocumentPropertySql.Allowed(scope.Origin)}}) <> 127
            RETURN;
            """;
        return values;
    }

    /// <summary>Ограниченная закрытая строка передачи, не включаемая в журналы и полное перечисление выбора.</summary>
    private sealed class AppearanceRow
    {
        public int Id { get; set; }
        public string Caption { get; set; } = "";
        public bool CanPlace { get; set; }
        public string RequiredSignatures { get; set; } = "";
        public long? ImageBytes { get; set; }
        public byte[]? Encoded { get; set; }
    }
}
