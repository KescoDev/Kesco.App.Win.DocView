using DocView.Application;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Исходный справочник EmployeeParser(EmpData,true) с исторической областью состояния и явными экранированными параметрами начала строки.</summary>
/// <remarks>Russian RL and English name permutations follow EmployeeParser, not the message recipient catalog.
/// Selected names have no active-state restriction. DataAccess owns connections, deadlines and failure translation.
/// XML integer batches and ROW_NUMBER use SQL2008R2 syntax; production collation/driver verification is separate.</remarks>
public sealed partial class SqlCatalogStore : ISearchEmployeeReader
{
    /// <inheritdoc />
    public Task<LookupPage> ReadSearchEmployeesAsync(EmployeeSearch search, PageRequest page, CancellationToken token) => Translate(async () =>
    {
        string condition = search.Browse ? "1=1" : search.Words.Count switch
        {
            1 => "(ФамилияRL LIKE @R1 ESCAPE N'~' OR ИмяRL LIKE @R1 ESCAPE N'~' OR LastName LIKE @R1 ESCAPE N'~' OR FirstName LIKE @R1 ESCAPE N'~')",
            2 => "((ФамилияRL LIKE @R1 ESCAPE N'~' AND ИмяRL LIKE @R2 ESCAPE N'~') OR (ИмяRL LIKE @R1 ESCAPE N'~' AND ОтчествоRL LIKE @R2 ESCAPE N'~') OR (ИмяRL LIKE @R1 ESCAPE N'~' AND ФамилияRL LIKE @R2 ESCAPE N'~') OR (LastName LIKE @R1 ESCAPE N'~' AND FirstName LIKE @R2 ESCAPE N'~') OR (FirstName LIKE @R1 ESCAPE N'~' AND LastName LIKE @R2 ESCAPE N'~'))",
            3 => "((ФамилияRL LIKE @R1 ESCAPE N'~' AND ИмяRL LIKE @R2 ESCAPE N'~' AND ОтчествоRL LIKE @R3 ESCAPE N'~') OR (ИмяRL LIKE @R1 ESCAPE N'~' AND ОтчествоRL LIKE @R2 ESCAPE N'~' AND ФамилияRL LIKE @R3 ESCAPE N'~'))",
            _ => "1=0"
        };
        string? Prefix(int index) => index >= search.Folded.Count ? null : search.Folded[index].Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[").Replace("]", "~]") + "%";
        var rows = await (usersDatabase ?? database).QueryAsync<LookupEntry>("Catalog.SearchEmployees", TypeLanguage + """
            ;
            WITH Employees AS (
                SELECT КодСотрудника AS Id, CASE WHEN @Language = 'ru' THEN Сотрудник
                ELSE Employee
                END AS Caption, ROW_NUMBER () OVER (
                    ORDER BY CASE WHEN @Language = 'ru' THEN Сотрудник
                    ELSE Employee
                    END, КодСотрудника) AS RowNumber
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Состояние < 5
                AND
            """ + " " + condition + """
            ) SELECT Id,Caption FROM Employees WHERE RowNumber>@Offset AND RowNumber<=@EndRow ORDER BY RowNumber;
            """, new { R1 = Prefix(0), R2 = Prefix(1), R3 = Prefix(2), page.Offset, EndRow = page.Offset + page.Size + 1 }, token).ConfigureAwait(false);
        return new LookupPage(rows.Take(page.Size).ToArray(), rows.Count > page.Size);
    });
    /// <inheritdoc />
    public Task<IReadOnlyList<LookupEntry>> ReadSearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Translate(async () =>
    {
        string xml = new System.Xml.Linq.XElement("ids", ids.Select(id => new System.Xml.Linq.XElement("id", id))).ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        return await (usersDatabase ?? database).QueryAsync<LookupEntry>("Catalog.SearchEmployeeNames", TypeLanguage + """
            DECLARE @Names xml = CONVERT (xml, @Ids);
            SELECT employee.КодСотрудника AS Id,
            CASE WHEN @Language = 'ru' THEN employee.Сотрудник
            ELSE employee.Employee
            END AS Caption
            FROM Инвентаризация.dbo.Сотрудники employee
            JOIN @Names.nodes ('/ids/id') n (item) ON employee.КодСотрудника = n.item.value ('.', 'int');
            """, new { Ids = xml }, token).ConfigureAwait(false);
    });
}
