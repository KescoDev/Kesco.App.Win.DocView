using DocView.Application;
using DocView.DataAccess;
using Dapper;

namespace DocView.Persistence.SqlServer;

/// <summary>PhoneDALC.GetInternationalNumber against separately supplied DS_user, never DS_person or DS_doc.</summary>
public sealed class SqlFaxDialNumberResolver(IDatabaseExecutor inventory, int actorId, string workstation) : IFaxDialNumberResolver
{
    /// <inheritdoc />
    public async Task<string?> ResolveAsync(int actor, string number, CancellationToken token)
    {
        if (actor <= 0 || actor != actorId || number is not { Length: > 0 and <= 64 } || number.Any(char.IsControl) ||
            workstation is not { Length: > 0 and <= 128 } || workstation.Any(char.IsControl)) return null;
        var rows = await inventory.QueryAsync<string?>("Fax.Recipients.DialNumber", """
            IF (
                SELECT COUNT (*)
                FROM dbo.Сотрудники
                WHERE SID = SUSER_SID ()) <> 1
            RETURN;
            IF NOT EXISTS (
                SELECT 1
                FROM dbo.Сотрудники
                WHERE SID = SUSER_SID ()
                AND КодСотрудника = @ActorId)
            RETURN;
            SELECT dbo.fn_НомерНабора2НомерМеждународный (@НомерНабора, null, @СетевоеИмя);
            """, new { ActorId = actor, НомерНабора = Ansi(number), СетевоеИмя = Ansi(workstation) }, token).ConfigureAwait(false);
        return rows.Count == 1 && !string.IsNullOrWhiteSpace(rows[0]) ? "+" + rows[0] : null;
    }
    private static DbString Ansi(string value) => new() { Value = value, IsAnsi = true, Length = value.Length };
}
