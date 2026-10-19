using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Чтения DocumentNode и существующая условная замена закрепления владельца, независимые от текущих организации и дат архива.</summary>
public sealed partial class SqlCatalogStore : IPinnedDocumentStore
{
    /// <inheritdoc />
    public Task<PinnedDocumentSettings?> ReadPinnedAsync(CancellationToken token) => Translate(async () =>
    { var rows = await database.QueryAsync<string>("Catalog.Pins", """
        SELECT TOP (2) settings.КодыДокументовСвязующих
        FROM dbo.Настройки settings
        WHERE settings.SID = SUSER_SID ()
        AND (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) = 1;
        """, null, token).ConfigureAwait(false); return rows.Count == 0 ? null : new PinnedDocumentSettings(rows.Single()); });
    /// <inheritdoc />
    public Task<IReadOnlyList<CatalogDocument>> ReadPinnedRowsAsync(PinnedDocumentSettings settings, CancellationToken token) => Translate<IReadOnlyList<CatalogDocument>>(async () =>
    {
        if (settings.DocumentIds.Count == 0) return [];
        var parameters = CatalogSql.Parameters(CatalogPath.Root, new(null, CatalogGrouping.None, true)); parameters["Ids"] = settings.DocumentIds;
        return await database.QueryAsync<CatalogDocument>("Catalog.PinRows", CatalogSql.DocumentPrelude + $$"""
            SELECT {{CatalogSql.DocumentColumns}}
            FROM dbo.vwДокументы d
            LEFT
            JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
            WHERE d.КодДокумента IN @Ids
            ORDER BY d.КодДокумента;
            """, parameters, token).ConfigureAwait(false);
    });
    /// <inheritdoc />
    public Task<DocumentDetails?> ReadNodeDetailsAsync(DocumentNodeContext context, int id, CancellationToken token) => Translate(async () =>
    {
        var parameters = new Dictionary<string, object?> { ["Id"] = id }; DocumentNodeSql.Parameters(context, parameters);
        var rows = await database.QueryAsync<DocumentDetails>("Catalog.NodeDetails", $$"""
            SELECT d.КодДокумента AS DocumentId,
            COALESCE (NULLIF (d.НазваниеДокумента, N''), type.ТипДокумента, N'') AS Title,
            COALESCE (type.ТипДокумента, N'') AS TypeName,
            COALESCE (d.НомерДокумента, N'') AS Number,
            d.ДатаДокумента AS DocumentDate,
            COALESCE (d.Описание, N'') AS Description,
            d.Защищен AS Protection,
            d.КодИзображенияДокументаОсновного AS MainImageId,
            d.Сохранено AS SavedAt,
            d.Изменено AS ModifiedAt
            FROM dbo.vwДокументы d
            LEFT
            JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента = d.КодТипаДокумента
            WHERE d.КодДокумента = @Id
            AND {{DocumentNodeSql.Filter}};
            """, parameters, token).ConfigureAwait(false); return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<CatalogWriteReceipt> SavePinnedAsync(PinnedDocumentSettings value, PinnedDocumentSettings expected, CancellationToken token) => Translate(async () =>
    {
        PinnedDocumentSettings.ValidateEdit(value, expected);
        int[] additions = value.DocumentIds.Except(expected.DocumentIds).ToArray();
        return await ExecuteSettingsWriteAsync("Catalog.SavePins", WritePrelude + """
            IF @SettingsCount <> 1
            OR NOT EXISTS (
                SELECT 1
                FROM dbo.Настройки
                WHERE SID = SUSER_SID ()
                AND КодыДокументовСвязующих = @Original
                AND DATALENGTH (КодыДокументовСвязующих) = DATALENGTH (CONVERT (varchar (1000), @Original)))
            BEGIN
                SELECT 1 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            IF (
                SELECT COUNT (*)
                FROM dbo.vwДокументы
                WHERE КодДокумента IN @Additions) <> @AdditionCount
            BEGIN
                SELECT 5 AS Outcome,
                0 AS ChangedCount;
                RETURN;
            END;
            UPDATE dbo.vwНастройки SET КодыДокументовСвязующих = @Value
            WHERE КодыДокументовСвязующих = @Original
            AND DATALENGTH (КодыДокументовСвязующих) = DATALENGTH (CONVERT (varchar (1000), @Original));
            SELECT CASE WHEN @@ROWCOUNT = 1 THEN 0
            ELSE 1
            END AS Outcome,
            @@ROWCOUNT AS ChangedCount;
            """, new { expected.Original, Value = new Dapper.DbString { Value = value.Original, IsAnsi = true, Length = Math.Max(1, value.Original.Length) }, Additions = additions, AdditionCount = additions.Length }, token).ConfigureAwait(false);
    });
}
