using DocView.Application;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlDocumentContentReader
{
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
