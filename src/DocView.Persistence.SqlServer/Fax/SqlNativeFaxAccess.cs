using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Фактическая область прежних папки и возможностей факса, видимая по SID, без выдачи прав и исследования разрешений.</summary>
/// <remarks>Legacy FaxFolderDALC reads vwПапкиФаксов.Путь and the authenticated fax view; its save/edit commands
/// rely on existing view/RPC permissions and filesystem ACLs. Visibility is not proof that a future write will
/// succeed. This adapter preserves that envelope; each operation still uses the original SQL/held-file path and
/// handles actual denial. Telephony/mail resend remain disabled until their independent configured producers exist.</remarks>
public sealed class SqlNativeFaxAccess(IDatabaseExecutor database, bool mailConfigured = false, ExternalFolderCatalog? folders = null) : IFaxOperatorRights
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

    /// <summary>Читает исходный путь папки для точных исполнителя и направления; без угаданного пути и идентификатора из имени.</summary>
    public async Task<string?> ReadFolderPathAsync(int actorId, int folderId, FaxDirection direction, CancellationToken token)
    {
        if (actorId <= 0 || folderId <= 0 || !Enum.IsDefined(direction)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        if (folders is not null)
        {
            var current = await new SqlAuthorizedFaxFolderReader(database).FindAsync(actorId, folderId, direction, true, token).ConfigureAwait(false);
            return current is null ? null : await folders.ResolveFaxAsync(actorId, current, token).ConfigureAwait(false);
        }
        var rows = await database.QueryAsync<string>("Fax.Folder", Identity + """
            SELECT TOP (2) Путь
            FROM vwПапкиФаксов
            WHERE КодПапкиФаксов = @FolderId
            AND Direction = @Direction;
            """, new { ActorId = actorId, FolderId = folderId, Direction = (int)direction }, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        if (rows.Count != 1 || string.IsNullOrWhiteSpace(rows[0]) || rows[0].Length > 2048 || !Path.IsPathFullyQualified(rows[0]))
            throw new DeliveryRefusalException(DeliveryIssue.Unavailable);
        return rows[0];
    }

    /// <inheritdoc />
    public async ValueTask<FaxRights> ReadAsync(int actorId, int faxId, FaxDirection direction, CancellationToken token)
    {
        if (actorId <= 0 || faxId <= 0 || !Enum.IsDefined(direction)) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await database.QueryAsync<int>("Fax.Access", Identity + """
            SELECT TOP (2) f.КодФакса
            FROM vwФаксы f
            INNER
            JOIN vwПапкиФаксов p ON p.КодПапкиФаксов = f.КодПапкиФаксов
            WHERE f.КодФакса = @FaxId
            AND f.Direction = @Direction
            AND p.Direction = @Direction;
            """, new { ActorId = actorId, FaxId = faxId, Direction = (int)direction }, token).ConfigureAwait(false);
        bool visible = rows.Count == 1 && rows[0] == faxId;
        bool email = false;
        if (visible && mailConfigured)
        {
            // Исходные полномочия несохранённого источника независимы от видимости факса и архивного Download.
            var unsaved = await new SqlDocumentReleaseRightsReader(database).ReadAsync(null, token).ConfigureAwait(false);
            email = unsaved.Succeeded && unsaved.Value!.CanEmail;
        }
        return new(visible, visible && direction == FaxDirection.Incoming, visible, email, false);
    }
}
