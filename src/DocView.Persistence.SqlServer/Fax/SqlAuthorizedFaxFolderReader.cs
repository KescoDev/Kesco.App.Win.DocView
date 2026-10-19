using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходное представление папок факсов, видимых по SID, с разбиением на страницы без отбрасывания папок после первого настроенного идентификатора.</summary>
public sealed class SqlAuthorizedFaxFolderReader(IDatabaseExecutor database) : IAuthorizedFaxFolderReader
{
    private const string Identity = """
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()
            AND КодСотрудника = @ActorId)
        RETURN;
        """;
    /// <inheritdoc />
    public async Task<AuthorizedFaxFolderPage> ReadAsync(int actor, FaxDirection direction, int offset, bool russian, CancellationToken token)
    {
        Validate(actor, direction);
        if (offset < 0 || offset > int.MaxValue - 101 || offset % 100 != 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await database.QueryAsync<Row>("Fax.Folders.Page", Identity + """
            ;
            WITH Visible AS (
                SELECT КодПапкиФаксов AS Id, Direction, CASE WHEN @Russian = 1 THEN ПапкаФаксов
                ELSE ПапкаФаксовЛат
                END AS Caption, Путь AS Path, ROW_NUMBER () OVER (
                    ORDER BY ПапкаФаксов, КодПапкиФаксов) AS RowNumber
                FROM vwПапкиФаксов
                WHERE Direction = @Direction)
            SELECT Id,
            Direction,
            Caption,
            Path
            FROM Visible
            WHERE RowNumber > @Offset
            AND RowNumber <= @EndRow
            ORDER BY RowNumber;
            """, new { ActorId = actor, Direction = (int)direction, Russian = russian, Offset = offset, EndRow = offset + 101 }, token).ConfigureAwait(false);
        if (rows.Count > 101 || rows.Select(row => row.Id).Distinct().Count() != rows.Count) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return new(rows.Take(100).Select(row => Map(row, direction)).ToImmutableArray(), rows.Count > 100);
    }
    /// <inheritdoc />
    public async Task<AuthorizedFaxFolder?> FindAsync(int actor, int folder, FaxDirection direction, bool russian, CancellationToken token)
    {
        Validate(actor, direction); if (folder <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await database.QueryAsync<Row>("Fax.Folders.Find", Identity + """
            SELECT TOP (2) КодПапкиФаксов AS Id,
            Direction,
            CASE WHEN @Russian = 1 THEN ПапкаФаксов
            ELSE ПапкаФаксовЛат
            END AS Caption,
            Путь AS Path
            FROM vwПапкиФаксов
            WHERE КодПапкиФаксов = @FolderId
            AND Direction = @Direction;
            """, new { ActorId = actor, FolderId = folder, Direction = (int)direction, Russian = russian }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || rows[0].Id != folder) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return Map(rows[0], direction);
    }
    private static void Validate(int actor, FaxDirection direction)
    { if (actor <= 0 || !Enum.IsDefined(direction)) throw new DeliveryRefusalException(DeliveryIssue.Invalid); }
    private static AuthorizedFaxFolder Map(Row row, FaxDirection direction)
    {
        if (row.Id <= 0 || row.Direction != (int)direction || string.IsNullOrWhiteSpace(row.Caption) || row.Caption.Length > 1024 ||
            string.IsNullOrWhiteSpace(row.Path) || row.Path.Length > 2048) throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return new(row.Id, direction, row.Caption, row.Path);
    }
    private sealed record Row(int Id, int Direction, string Caption, string Path);
}
