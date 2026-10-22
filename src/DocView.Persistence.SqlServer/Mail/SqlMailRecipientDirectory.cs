using System.Collections.Immutable;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Reads legacy fn_ЛицаВнешниеEmail for an explicitly chosen person through the configured DS_person executor.</summary>
public sealed class SqlMailRecipientDirectory(IDatabaseExecutor persons) : IMailRecipientDirectory
{
    /// <inheritdoc />
    public async Task<ImmutableArray<MailRecipient>> ReadAsync(int actorId, int personId, CancellationToken token)
    {
        if (actorId <= 0 || personId <= 0) throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var rows = await persons.QueryAsync<Row>("Mail.Recipients.Person", """
            IF (SELECT COUNT(*) FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID())<>1 RETURN;
            IF NOT EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() AND КодСотрудника=@ActorId) RETURN;
            SELECT TOP (101) КодЛицаПолучателя AS PersonId,
                КодЛицаПолучателяПодчинённого AS SubordinatePersonId,
                Получатель AS Name, EmailПолучателя AS Address
            FROM Справочники.dbo.fn_ЛицаВнешниеEmail(@PersonId);
            """, new { ActorId = actorId, PersonId = personId }, token).ConfigureAwait(false);
        if (rows.Count > 100 || rows.Any(x => x.PersonId <= 0 || x.SubordinatePersonId is < 0 || x.Address?.Length > 320 || x.Name?.Length > 512))
            throw new DeliveryRefusalException(DeliveryIssue.Capacity);
        return [.. rows.Where(x => !string.IsNullOrWhiteSpace(x.Address)).Select(x => new MailRecipient(x.Address!,
            (x.Name ?? "").Replace('\r', ' ').Replace('\n', ' '), x.PersonId, x.SubordinatePersonId is > 0 ? x.SubordinatePersonId : null))];
    }
    /// <summary>Exact aliases of the original external-person Email function.</summary>
    public sealed record Row(int PersonId, int? SubordinatePersonId, string? Name, string? Address);
}
