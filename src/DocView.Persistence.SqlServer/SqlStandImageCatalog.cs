using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Read-only main-image catalog for archives physically hosted on the current Windows stand.</summary>
/// <remarks>
/// Preserves authorized views, folder membership and one-based stored rotations. Does not call legacy
/// local-server discovery, which requires missing master procedures and starts replication. Remote archive
/// discovery/replication remains a separate unimplemented production adapter, never silently simulated.
/// </remarks>
public sealed class SqlStandImageCatalog(IDatabaseExecutor database, string machineName) : IDocumentImageCatalog
{
    /// <inheritdoc />
    public async Task<DocumentImage?> FindMainImageAsync(WorkFolderKey folder, int documentId, int pageIndex, CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT TOP (17) i.КодИзображенияДокумента AS ImageId, i.КодДокумента AS DocumentId,
                RTRIM(i.ТипИзображения) AS Format, i.Страниц AS DeclaredPages,
                a.ЛокальныйПуть AS ArchiveRoot, ISNULL(r.УголПоворота,0) AS Rotation
            FROM dbo.vwДокументы d INNER JOIN dbo.vwИзображенияДокументов i
                ON i.КодИзображенияДокумента=d.КодИзображенияДокументаОсновного AND i.КодДокумента=d.КодДокумента
            INNER JOIN dbo.АрхивыИзображений_ИзображенияДокументов c ON c.КодИзображенияДокумента=i.КодИзображенияДокумента
            INNER JOIN dbo.АрхивыИзображений a ON a.КодАрхиваИзображений=c.КодАрхиваИзображений AND a.Сервер=@MachineName
            LEFT JOIN dbo.vwИзображенияДокументовСтраницы r ON r.КодИзображенияДокумента=i.КодИзображенияДокумента AND r.НомерСтраницы=@PageNumber
            WHERE d.КодДокумента=@DocumentId AND EXISTS(
                SELECT 1 FROM dbo.vwДокументыВРаботе w WHERE w.КодДокумента=d.КодДокумента AND w.КодСотрудника=@EmployeeId
                AND ((@FolderId IS NULL AND w.КодПапкиДокументов IS NULL) OR w.КодПапкиДокументов=@FolderId))
            ORDER BY a.КодАрхиваИзображений;
            """;
        try
        {
            var rows = await database.QueryAsync<ImageRow>("Preview.MainImage", sql,
                new { folder.EmployeeId, folder.FolderId, DocumentId = documentId, PageNumber = checked(pageIndex + 1), MachineName = machineName }, cancellationToken).ConfigureAwait(false);
            if (rows.Count == 0) return null;
            if (rows.Count > 16 || rows.Any(r => r.ImageId != rows[0].ImageId || r.Rotation != rows[0].Rotation) || rows[0].Rotation is not (0 or 90 or 180 or 270))
                throw new InvalidDataException("Invalid image locations or rotation.");
            var first = rows[0];
            return new(first.ImageId, first.DocumentId, first.Format, first.DeclaredPages, rows.Select(r => r.ArchiveRoot).Distinct().ToArray(), first.Rotation / 90);
        }
        catch (DatabaseFailureException error) { throw new ArchiveAccessException(error.OperationId.ToString(), error.Kind == DatabaseFailureKind.Timeout); }
    }

    private sealed record ImageRow(int ImageId, int DocumentId, string Format, int DeclaredPages, string ArchiveRoot, int Rotation);
}
