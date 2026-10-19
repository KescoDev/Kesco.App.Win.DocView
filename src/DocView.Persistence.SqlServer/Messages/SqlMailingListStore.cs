using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Управление списками SQL 2008 R2 с сохранением разрешённых представлений, действий интерфейса только владельца и существующих внешних ключей и триггеров.</summary>
/// <remarks>All execution/transactions belong to DataAccess. Writes lock the own header and replace only the
/// requested member or sharing set. There is no optimistic version in legacy: last committed save wins.
/// Reads are bounded/materialized, cancellation propagates, and no provider operation retries or changes schema.</remarks>
public sealed class SqlMailingListStore(ITransactionalDatabaseExecutor database) : IMailingListStore
{
    /// <inheritdoc />
    public Task<SelectionPage<MailingListSummary>> ListAsync(PageRequest page,bool sortByAuthor,CancellationToken token)=>Translate<SelectionPage<MailingListSummary>>(async()=>
    {
        var rows=await database.QueryAsync<ListRow>("MailingList.List",Identity+"""
            ;
            WITH Lists AS (
                SELECT v.КодСпискаРассылки AS Id, v.СписокРассылки AS Name, v.Автор AS Author, CONVERT (bit, v.Edit) AS CanEdit,
                CONVERT (bit, CASE WHEN v.Edit = 1
                    AND EXISTS (
                        SELECT 1
                        FROM dbo.СпискиРассылкиОбщие s
                        WHERE s.КодСпискаРассылки = v.КодСпискаРассылки) THEN 1
                    ELSE 0
                    END) AS HasShares, ROW_NUMBER () OVER (
                    ORDER BY CASE WHEN @ByAuthor = 1 THEN v.Автор
                    ELSE ''
                    END, v.СписокРассылки, v.КодСпискаРассылки) AS RowNumber
                FROM dbo.vwСпискиРассылкиВсе v)
            SELECT Id,
            Name,
            Author,
            CanEdit,
            HasShares
            FROM Lists
            WHERE RowNumber > @Offset
            AND RowNumber <= @End
            ORDER BY RowNumber;
            """,new{ByAuthor=sortByAuthor,page.Offset,End=page.Offset+page.Size+1},token).ConfigureAwait(false);
        return new(rows.Take(page.Size).Select(x=>x.Model()).ToArray(),rows.Count>page.Size);
    });

    /// <inheritdoc />
    public Task<MailingListDetails?> GetAsync(int id,CancellationToken token)=>Translate<MailingListDetails?>(async()=>
    {
        var rows=await database.QueryAsync<DetailRow>("MailingList.Get",Identity+"""
            SELECT TOP (20002) v.КодСпискаРассылки AS Id,
            v.СписокРассылки AS Name,
            v.Автор AS Author,
            CONVERT (bit, v.Edit) AS CanEdit,
            CONVERT (bit, CASE WHEN v.Edit = 1
                AND EXISTS (
                    SELECT 1
                    FROM dbo.СпискиРассылкиОбщие s
                    WHERE s.КодСпискаРассылки = v.КодСпискаРассылки) THEN 1
                ELSE 0
                END) AS HasShares,
            x.Kind,
            x.EmployeeId,
            x.EmployeeName
            FROM dbo.vwСпискиРассылкиВсе v CROSS APPLY (
                SELECT 0 AS Kind, CAST (NULL AS int) AS EmployeeId, CAST (NULL AS nvarchar (255)) AS EmployeeName
                UNION ALL
                SELECT 1, e.КодСотрудника, CASE WHEN @Language = 'ru' THEN e.Сотрудник
                ELSE e.Employee
                END
                FROM dbo.vwСпискиРассылкиСотрудникиВсе m
                JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = m.КодСотрудника
                WHERE m.КодСпискаРассылки = v.КодСпискаРассылки
                UNION ALL
                SELECT 2, e.КодСотрудника, CASE WHEN @Language = 'ru' THEN e.Сотрудник
                ELSE e.Employee
                END
                FROM dbo.vwСпискиРассылкиОбщие s
                JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника = s.КодСотрудника
                WHERE s.КодСпискаРассылки = v.КодСпискаРассылки
                AND v.Edit = 1) x
            WHERE v.КодСпискаРассылки = @Id
            ORDER BY x.Kind,
            x.EmployeeName,
            x.EmployeeId;
            """,new{Id=id},token).ConfigureAwait(false);
        if(rows.Count==0)return null;
        if(rows.Count>20001 || rows.Count(x=>x.Kind==1)>10000 || rows.Count(x=>x.Kind==2)>10000)throw new InvalidDataException("Mailing list exceeds editor capacity.");
        var first=rows[0];return new(first.Model(),rows.Where(x=>x.Kind==1).Select(x=>x.Employee()).ToArray(),rows.Where(x=>x.Kind==2).Select(x=>x.Employee()).ToArray());
    });

    /// <inheritdoc />
    public Task<SelectionPage<MessageEmployee>> SearchEmployeesAsync(string query,PageRequest page,CancellationToken token)=>Translate<SelectionPage<MessageEmployee>>(async()=>
    {
        var search=new EmployeeSearch(query);string condition=search.Browse?"1=1":search.Words.Count switch
        {
            1=>"(Login LIKE @P1 OR ФамилияRL LIKE @R1 OR ИмяRL LIKE @R1 OR LastName LIKE @P1 OR FirstName LIKE @P1)",
            2=>"((ФамилияRL LIKE @R1 AND ИмяRL LIKE @R2) OR (ИмяRL LIKE @R1 AND ОтчествоRL LIKE @R2) OR (ИмяRL LIKE @R1 AND ФамилияRL LIKE @R2) OR (LastName LIKE @R1 AND FirstName LIKE @R2) OR (FirstName LIKE @R1 AND LastName LIKE @R2))",
            3=>"((ФамилияRL LIKE @R1 AND ИмяRL LIKE @R2 AND ОтчествоRL LIKE @R3) OR (ИмяRL LIKE @R1 AND ОтчествоRL LIKE @R2 AND ФамилияRL LIKE @R3))",
            _=>"1=0"
        };
        var rows=await database.QueryAsync<MessageEmployee>("MailingList.Employees",Identity+"""
            ;
            WITH Employees AS (
                SELECT КодСотрудника AS Id, CASE WHEN @Language = 'ru' THEN Сотрудник
                ELSE Employee
                END AS Name, ROW_NUMBER () OVER (
                    ORDER BY CASE WHEN @Language = 'ru' THEN Сотрудник
                    ELSE Employee
                    END, КодСотрудника) AS RowNumber
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Состояние < 3
                AND AccountDisabled IS NOT NULL
                AND
            """+" "+condition+"""
            ) SELECT Id,Name FROM Employees WHERE RowNumber>@Offset AND RowNumber<=@End ORDER BY RowNumber;
            """,new{page.Offset,End=page.Offset+page.Size+1,P1=Prefix(search.Words,0),R1=Prefix(search.Folded,0),R2=Prefix(search.Folded,1),R3=Prefix(search.Folded,2)},token).ConfigureAwait(false);
        return new(rows.Take(page.Size).ToArray(),rows.Count>page.Size);
    });

    /// <inheritdoc />
    public Task<int?> SaveAsync(int? id,string name,IReadOnlyList<int> members,CancellationToken token)=>Translate(async()=>
    {
        var rows=await database.WriteAsync<int>("MailingList.Save",OwnWrite+Employees+"""
            IF NOT EXISTS (
                SELECT 1
                FROM @Employees)
            BEGIN
                RAISERROR ('Empty member list', 16, 1);
                RETURN;
            END;
            IF @Id IS NULL
            BEGIN
                INSERT dbo.vwСпискиРассылки (СписокРассылки, КодСотрудника) VALUES (@Name, @Current);
                SET @Id = CONVERT (int, SCOPE_IDENTITY ());
            END
            ELSE
            UPDATE dbo.vwСпискиРассылки SET СписокРассылки = @Name
            WHERE КодСпискаРассылки = @Id
            AND КодСотрудника = @Current;
            DELETE dbo.vwСпискиРассылкиСотрудники
            WHERE КодСпискаРассылки = @Id;
            INSERT dbo.vwСпискиРассылкиСотрудники (КодСпискаРассылки, КодСотрудника)
            SELECT @Id,
            Id
            FROM @Employees;
            SELECT @Id;
            """,new{Id=id,Name=name,EmployeeXml=Xml(members)},token).ConfigureAwait(false);
        return rows.Count==0?(int?)null:rows.Single();
    });
    /// <inheritdoc />
    public Task<bool> ShareAsync(int id,IReadOnlyList<int> employees,CancellationToken token)=>Translate(async()=>
    {
        var rows=await database.WriteAsync<int>("MailingList.Share",OwnWrite+Employees+"""
            DELETE dbo.vwСпискиРассылкиОбщие
            WHERE КодСпискаРассылки = @Id;
            INSERT dbo.vwСпискиРассылкиОбщие (КодСпискаРассылки, КодСотрудника)
            SELECT @Id,
            Id
            FROM @Employees;
            SELECT 1;
            """,new{Id=id,EmployeeXml=Xml(employees)},token).ConfigureAwait(false);return rows.Count==1 && rows[0]==1;
    });
    /// <inheritdoc />
    public Task<bool> DeleteAsync(int id,CancellationToken token)=>Translate(async()=>
    {
        var rows=await database.WriteAsync<int>("MailingList.Delete",OwnWrite+"""
            DELETE dbo.vwСпискиРассылки
            WHERE КодСпискаРассылки = @Id
            AND КодСотрудника = @Current;
            SELECT 1;
            """,new{Id=id},token).ConfigureAwait(false);return rows.Count==1 && rows[0]==1;
    });
    private static string Prefix(IReadOnlyList<string> words,int index)=>index<words.Count?words[index].Replace("[","[[]").Replace("_","[_]").Replace("%","[%]")+"%":"";
    private static string Xml(IReadOnlyList<int> ids)=>new XElement("employees",ids.Select(id=>new XElement("e",new XAttribute("id",id)))).ToString(SaveOptions.DisableFormatting);
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {try{return await action().ConfigureAwait(false);}catch(DatabaseFailureException error){throw new MailingListException(error.OperationId.ToString("N"));}}

    // Unique SID mapping prevents ambiguous operator/owner attribution; no credential or impersonation input enters this port.
    private const string Identity="""
        SET NOCOUNT ON;
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        DECLARE @Current int,
        @Language varchar (10);
        SELECT @Current = КодСотрудника,
        @Language = Язык
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ();
        
        """;
    private const string OwnWrite="""
        SET NOCOUNT ON;
        IF (
            SELECT COUNT (*)
            FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
            WHERE SID = SUSER_SID ()) <> 1
        RETURN;
        DECLARE @Current int;
        SELECT @Current = КодСотрудника
        FROM Инвентаризация.dbo.Сотрудники WITH (HOLDLOCK)
        WHERE SID = SUSER_SID ();
        IF @Id IS NOT NULL
        AND NOT EXISTS (
            SELECT 1
            FROM dbo.СпискиРассылки WITH (UPDLOCK, HOLDLOCK)
            WHERE КодСпискаРассылки = @Id
            AND КодСотрудника = @Current)
        RETURN;
        
        """;
    private const string Employees="""
        DECLARE @Xml xml = CONVERT (xml, @EmployeeXml);
        DECLARE @Employees table (Id int PRIMARY KEY);
        INSERT @Employees
        SELECT DISTINCT n.e.value ('@id', 'int')
        FROM @Xml.nodes ('/employees/e') n (e);
        IF EXISTS (
            SELECT 1
            FROM @Employees x
            WHERE NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники e WITH (HOLDLOCK)
                WHERE e.КодСотрудника = x.Id))
        BEGIN
            RAISERROR ('Employee unavailable', 16, 1);
            RETURN;
        END;
        
        """;
    private class ListRow
    {
        public int Id{get;set;}public string Name{get;set;}="";public string Author{get;set;}="";public bool CanEdit{get;set;}public bool HasShares{get;set;}
        internal MailingListSummary Model()=>new(Id,Name,Author,CanEdit,HasShares);
    }
    private sealed class DetailRow:ListRow
    {
        public int Kind{get;set;}public int? EmployeeId{get;set;}public string? EmployeeName{get;set;}
        internal MessageEmployee Employee()=>new(EmployeeId??throw new InvalidDataException("Missing employee identity."),EmployeeName??"");
    }
}
