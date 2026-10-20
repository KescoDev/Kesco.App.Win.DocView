using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlDocumentContentReader
{
    public async Task<IReadOnlyDictionary<int,int>> ReadImageRotationsAsync(DocumentReadContext context,DocumentImageMetadata image,CancellationToken token)
    {
        var values = new Dictionary<string,object?> { ["DocumentId"] = image.DocumentId, ["ImageId"] = image.ImageId, ["Limit"] = DocumentEditingState.MaximumPages + 1 };
        var (prelude,filter) = DocumentReadSql.For(context,values);
        var rows = await Query<ImageRotationRow>("Content.ImageRotations",prelude + $$"""
            SELECT TOP (@Limit) i.КодИзображенияДокумента AS ImageId,
                CONVERT(int, p.НомерСтраницы) AS PageNumber,
                CONVERT(int, p.УголПоворота) AS Degrees
            FROM dbo.vwДокументы d
            INNER JOIN dbo.vwИзображенияДокументов i ON i.КодДокумента = d.КодДокумента
            LEFT JOIN dbo.vwИзображенияДокументовСтраницы p ON p.КодИзображенияДокумента = i.КодИзображенияДокумента
            WHERE d.КодДокумента = @DocumentId AND i.КодИзображенияДокумента = @ImageId AND ({{filter}});
            """,values,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if(rows.Count == 0) throw new DocumentContentException("Доступ к изображению отозван.");
        // The stored page count may be stale. Preserve the complete sparse map within
        // the protocol bound so pages discovered from the snapshot retain their rotations.
        if(rows.Count > DocumentEditingState.MaximumPages || rows.Any(x => x.ImageId != image.ImageId || x.PageNumber is <= 0 || x.PageNumber > DocumentEditingState.MaximumPages || x.PageNumber is not null && x.Degrees is not (0 or 90 or 180 or 270))) throw new InvalidDataException("Invalid complete rotations.");
        var stored = rows.Where(x => x.PageNumber is not null).ToArray();
        if(stored.Select(x => x.PageNumber).Distinct().Count() != stored.Length || stored.Length > 0 && stored.Length != rows.Count) throw new InvalidDataException("Invalid complete rotation identities.");
        return stored.ToDictionary(x => x.PageNumber!.Value - 1,x => x.Degrees!.Value / 90);
    }
    private sealed record ImageRotationRow(int ImageId,int? PageNumber,int? Degrees);
    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<int, int>> ReadRotationsAsync(int imageId, IReadOnlyList<int> pages, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        ArgumentNullException.ThrowIfNull(pages);
        if (pages.Count > ThumbnailImageLoad.MaximumBatch || pages.Any(x => x < 0 || x == int.MaxValue))
            throw new ArgumentException("Invalid bounded rotation batch.", nameof(pages));
        var indices = pages.Distinct().Order().ToArray();
        token.ThrowIfCancellationRequested();
        if (indices.Length == 0) return new Dictionary<int, int>();
        var values = new Dictionary<string, object?> { ["ImageId"] = imageId };
        for (int i = 0; i < indices.Length; i++) values.Add("Page" + i, checked(indices[i] + 1));
        var parameters = string.Join(",", Enumerable.Range(0, indices.Length).Select(i => "@Page" + i));
        // Existing security view and connection retain their server-side protections. No document/copy reread.
        var rows = await Query<RotationRow>("Content.ThumbnailRotations", $$"""
            SELECT TOP (129) КодИзображенияДокумента AS ImageId,
            CONVERT (int, НомерСтраницы) AS PageNumber,
            CONVERT (int, УголПоворота) AS Degrees
            FROM dbo.vwИзображенияДокументовСтраницы
            WHERE КодИзображенияДокумента = @ImageId
            AND НомерСтраницы IN ({{parameters}});
            """, values, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (rows.Count > indices.Length || rows.Any(x => x.ImageId != imageId || !indices.Contains(x.PageNumber - 1) || x.Degrees is not (0 or 90 or 180 or 270)) ||
            rows.Select(x => x.PageNumber).Distinct().Count() != rows.Count) throw new InvalidDataException("Invalid rotation result.");
        return rows.ToDictionary(x => x.PageNumber - 1, x => x.Degrees / 90);
    }

    private sealed record RotationRow(int ImageId, int PageNumber, int Degrees);
}
