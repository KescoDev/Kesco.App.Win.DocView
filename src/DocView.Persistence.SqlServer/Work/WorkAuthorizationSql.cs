namespace DocView.Persistence.SqlServer;

/// <summary>Проверяет полномочия зафиксированного рабочего сотрудника отдельно от управления папками только собственника.</summary>
/// <remarks>Mirrors fn_ТекущийСотрудник: unique SID, optional common employee and one level of current substitutions.
/// Write locks protect the authorization rows until DataAccess commits. Time is checked when the action starts;
/// an expired/revoked context cannot be rescued by a previously loaded UI snapshot. No SQL role is granted.</remarks>
internal static class WorkAuthorizationSql
{
    internal const string Read = """
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.fn_ТекущийСотрудник ()
            WHERE КодСотрудника = @EmployeeId)
        RETURN;
        
        """;

    // Lock the actual actor/common mapping and matching substitution ranges before consulting legacy NOLOCK views.
    // This prevents dirty grants and concurrent revocation while preserving the existing server date semantics.
    internal const string Write = """
        DECLARE @Actor int,
        @Common int,
        @AuthorizationLock int;
        SELECT @Actor = КодСотрудника,
        @Common = КодОбщегоСотрудника
        FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
        WHERE SID = SUSER_SID ();
        IF @@ROWCOUNT <> 1
        RETURN;
        SELECT @AuthorizationLock = КодЗамещенияСотрудников
        FROM Инвентаризация.dbo.ЗамещенияСотрудников WITH (HOLDLOCK)
        WHERE КодСотрудникаЗамещающего = @Actor
        OR КодСотрудникаЗамещающего = @Common;
        IF NOT EXISTS (
            SELECT 1
            FROM Инвентаризация.dbo.fn_ТекущийСотрудник ()
            WHERE КодСотрудника = @EmployeeId)
        RETURN;
        
        """;
}
