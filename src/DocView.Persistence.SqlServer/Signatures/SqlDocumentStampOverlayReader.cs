using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Адаптер чтения существующего штампа по прежней видимости изображения, а не правам размещения нового штампа.</summary>
/// <remarks>Exact origin/document/image guards and parameterized SQL2008R2, no DDL. One page metadata projection
/// or one bounded appearance per call. DataAccess owns connection/reader disposal; caller owns deadlines.
/// The original TVF uses NOLOCK internally; Application cross-checks persisted signatures but does not claim
/// a transactionally locked snapshot or durable write authority. Missing rotation rows mean the original zero.</remarks>
public sealed class SqlDocumentStampOverlayReader(IDatabaseExecutor database) : IDocumentStampOverlayReader, IDocumentImageStampReader
{
    public async Task<IReadOnlyList<DocumentStampOverlaySource>?> ReadImageDisplayAsync(DocumentSignatureScope scope,CancellationToken token)
        => (await ReadImageDisplayStateAsync(scope, token).ConfigureAwait(false))?.Stamps;

    public async Task<DocumentImageDisplayOverlays?> ReadImageDisplayStateAsync(DocumentSignatureScope scope,CancellationToken token)
    {
        var values = Parameters(scope,1,out var guard);
        values["Limit"] = DocumentStampOverlayService.MaximumStamps + 1;
        values["MaximumBytes"] = DocumentStampCatalogService.MaximumAppearanceBytes;
        values["MaximumImageBytes"] = DocumentStampOverlayService.MaximumDisplayImageBytes;
        var rows = await Query("Stamp.DisplayImage",guard + $$"""
            SELECT TOP (@Limit) {{Projection}},
                CONVERT(bit,CASE WHEN EXISTS (
                    SELECT 1 FROM dbo.ПодписиДокументов a
                    WHERE a.КодИзображенияДокумента = @ImageId AND a.ТипПодписи = 2
                ) THEN 1 ELSE 0 END) AS IsAnnulled,
                CASE WHEN s.ТипПодписи = 100
                    AND DATALENGTH(s.Изображение) BETWEEN 1 AND @MaximumBytes
                    AND SUM(CASE WHEN s.ТипПодписи = 100 THEN CONVERT(bigint,COALESCE(DATALENGTH(s.Изображение),0)) ELSE 0 END) OVER() <= @MaximumImageBytes
                    THEN CONVERT(varbinary(max),s.Изображение) ELSE NULL END AS Encoded
            FROM dbo.vwИзображенияДокументов i
            LEFT JOIN dbo.fn_ШтампыНаИзображении(@ImageId) s ON s.КодИзображенияДокумента = i.КодИзображенияДокумента AND s.ТипПодписи IN (100,101)
            WHERE i.КодИзображенияДокумента = @ImageId AND i.КодДокумента = @DocumentId
            ORDER BY s.КодПодписиДокумента;
            """,values,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(rows.Count == 0) return null;
        if(rows.Count > DocumentStampOverlayService.MaximumStamps || rows.Count > 1 && rows.Any(x => x.Id is null)) throw new InvalidDataException("Invalid image display stamps.");
        return new(rows.Where(x => x.Id is not null).Select(x => new DocumentStampOverlaySource(x.Overlay(),x.Encoded)).ToArray(), rows[0].IsAnnulled);
    }
    /// <inheritdoc/>
    public async Task<DocumentStampPageSource?> ReadPageAsync(DocumentSignatureScope scope, int page, CancellationToken token)
    {
        var values = Parameters(scope, page, out var guard); values["Limit"] = DocumentStampOverlayService.MaximumStamps + 1;
        var rows = await Query("Stamp.Page", guard + $$"""
            SELECT TOP (@Limit) @Page AS RequestedPage,
            COALESCE (p.УголПоворота, 0) AS PageRotation,
            {{Projection}}
            FROM dbo.vwИзображенияДокументов i
            LEFT
            JOIN dbo.vwИзображенияДокументовСтраницы p ON p.КодИзображенияДокумента = i.КодИзображенияДокумента
            AND p.НомерСтраницы = @Page
            LEFT
            JOIN dbo.fn_ШтампыНаИзображении (@ImageId) s ON s.КодИзображенияДокумента = i.КодИзображенияДокумента
            AND s.Page = @Page
            WHERE i.КодИзображенияДокумента = @ImageId
            AND i.КодДокумента = @DocumentId
            ORDER BY s.КодПодписиДокумента;
            """, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        int rotation = rows[0].PageRotation;
        if (rows.Any(x => x.RequestedPage != page || x.PageRotation != rotation) || rows.Count > 1 && rows.Any(x => x.Id is null))
            throw new InvalidDataException("Invalid stamp page rows.");
        return new(page, rotation, rows.Where(x => x.Id is not null).Select(x => x.Overlay()).ToArray());
    }

    /// <inheritdoc/>
    public async Task<DocumentStampOverlaySource?> ReadAppearanceAsync(DocumentSignatureScope scope, int page, int signatureId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(signatureId);
        var values = Parameters(scope, page, out var guard); values["SignatureId"] = signatureId;
        values["MaximumBytes"] = DocumentStampCatalogService.MaximumAppearanceBytes;
        var rows = await Query("Stamp.OverlayAppearance", guard + $$"""
            SELECT TOP (2) {{Projection}},
            CASE WHEN DATALENGTH (s.Изображение) BETWEEN 1
            AND @MaximumBytes THEN CONVERT (varbinary (max), s.Изображение)
            ELSE NULL
            END AS Encoded
            FROM dbo.fn_ШтампыНаИзображении (@ImageId) s
            WHERE s.КодДокумента = @DocumentId
            AND s.КодИзображенияДокумента = @ImageId
            AND s.Page = @Page
            AND s.КодПодписиДокумента = @SignatureId
            AND s.ТипПодписи = 100;
            """, values, token).ConfigureAwait(false);
        var row = rows.SingleOrDefault(); return row is null ? null : new(row.Overlay(), row.Encoded);
    }

    private async Task<IReadOnlyList<OverlayRow>> Query(string operation, string sql, Dictionary<string, object?> values, CancellationToken token)
    {
        try { return await database.QueryAsync<OverlayRow>(operation, sql, values, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new DocumentSignatureException(error.OperationId.ToString(), false); }
    }

    /// <summary>Разрешение чтения намеренно независимо от редактирования свойств и доступа размещения в выборе.</summary>
    private static Dictionary<string, object?> Parameters(DocumentSignatureScope scope, int page, out string guard)
    {
        ArgumentNullException.ThrowIfNull(scope); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(page);
        if (scope.ImageId is not > 0) throw new ArgumentException("An actual image is required.", nameof(scope));
        var values = new Dictionary<string, object?> { ["DocumentId"] = scope.DocumentId, ["ImageId"] = scope.ImageId, ["Page"] = page };
        var (prelude, filter) = DocumentReadSql.For(scope.Origin, values);
        guard = prelude + $$"""
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = @DocumentId
                AND ({{filter}}))
            RETURN;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.vwИзображенияДокументов
                WHERE КодДокумента = @DocumentId
                AND КодИзображенияДокумента = @ImageId)
            RETURN;
            """;
        return values;
    }

    private const string Projection = """
        s.КодПодписиДокумента AS Id,s.КодИзображенияДокумента AS ImageId,s.КодСотрудника AS ActorId,
        s.КодСотрудникаЗА AS EmployeeForId,s.Дата AS SignedAt,s.ТипПодписи AS Kind,s.КодШтампа AS StampId,
        s.Page,s.X,s.Y,s.Zoom,s.Rotate AS Rotation,CONVERT(bigint,DATALENGTH(s.Изображение)) AS ImageBytes
        """;

    /// <summary>Закрытая передача LEFT JOIN с допустимым null; null в идентификаторе означает только пустую страницу, а не искусственный штамп.</summary>
    private sealed class OverlayRow
    {
        public bool IsAnnulled { get; set; }
        public int RequestedPage { get; set; }
        public int PageRotation { get; set; }
        public int? Id { get; set; }
        public int? ImageId { get; set; }
        public int ActorId { get; set; }
        public int EmployeeForId { get; set; }
        public DateTime SignedAt { get; set; }
        public byte Kind { get; set; }
        public int? StampId { get; set; }
        public int? Page { get; set; }
        public int? X { get; set; }
        public int? Y { get; set; }
        public int? Zoom { get; set; }
        public int? Rotation { get; set; }
        public long? ImageBytes { get; set; }
        public byte[]? Encoded { get; set; }
        internal DocumentStampOverlay Overlay() => new(new(Id ?? throw new InvalidDataException("Missing stamp identity."),
            ImageId, ActorId, EmployeeForId, SignedAt, Kind, StampId, Page, X, Y, Zoom, Rotation), ImageBytes);
    }
}
