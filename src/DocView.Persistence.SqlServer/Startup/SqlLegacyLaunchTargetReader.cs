using DocView.Application;
using DocView.DataAccess;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный поиск идентификатора DocImageDALC.GetRow через исходное представление видимости SID без записи.</summary>
public sealed class SqlLegacyLaunchTargetReader(IDatabaseExecutor database) : ILegacyLaunchTargetReader
{
    /// <inheritdoc />
    public async Task<int?> ReadImageDocumentIdAsync(int imageId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        var rows = await database.QueryAsync<int>("Launch.ImageDocument", """
            SELECT TOP (2) КодДокумента
            FROM dbo.vwИзображенияДокументов
            WHERE КодИзображенияДокумента = @ImageId;
            """, new { ImageId = imageId }, token).ConfigureAwait(false);
        if (rows.Count > 1 || rows.Any(id => id <= 0)) throw new InvalidDataException("Invalid original image identity.");
        return rows.Count == 1 ? rows[0] : null;
    }
}
