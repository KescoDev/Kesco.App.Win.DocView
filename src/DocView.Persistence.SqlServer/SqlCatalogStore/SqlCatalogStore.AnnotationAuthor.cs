using DocView.Application;

namespace DocView.Persistence.SqlServer;

/// <summary>Прежнее указание авторства Employee.ShortName для подтверждённого сеанса БД без изменения схемы.</summary>
/// <remarks>SQL2008R2-compatible read, using the same SID identity as archive/capability providers. Russian ФИО
/// is the source GetEmployee(false) field, independently of UI language/substitution. DataAccess owns connection,
/// timeout/error translation; group/name is never placed in SQL text or diagnostics. No cross-DB write occurs.</remarks>
public sealed partial class SqlCatalogStore : IEditingAnnotationAuthorReader
{
    /// <inheritdoc />
    public Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<EditingAnnotationAuthor>("Editing.AnnotationAuthor", """
            SELECT TOP (2) КодСотрудника AS EmployeeId,
            ФИО AS [Group]
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ();
            """, null, token).ConfigureAwait(false);
        if (rows.Count > 1) throw new InvalidDataException("Ambiguous authenticated employee.");
        return rows.SingleOrDefault();
    });
}
