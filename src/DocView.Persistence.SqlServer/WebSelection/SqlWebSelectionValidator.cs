using System.Globalization;
using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Проверка HTTP-ответов выбора лиц и сотрудников только чтением через те же выбираемые справочники, что поиск каталога.</summary>
/// <remarks>Rechecks actual SID and optional exact document origin; callback IDs never choose SID or context.
/// Person rights remain in vwЛица; employees preserve existing Состояние/AccountDisabled filters. SQL2008R2 syntax,
/// bounded parameterized XML, no directory captions/disclosure or database writes. DataAccess owns resources/timeouts.</remarks>
public sealed class SqlWebSelectionValidator(IDatabaseExecutor database):IWebSelectionValidator
{
    /// <inheritdoc />
    public async Task<bool> ValidateAsync(WebSelectionContext context,IReadOnlyList<int> ids,CancellationToken token)
    {
        if(context.Kind is not(LookupKind.Person or LookupKind.Employee)||ids.Count>100||ids.Any(x=>x<=0)
            ||ids.Distinct().Count()!=ids.Count||!context.Multiple&&ids.Count>1)return false;
        var values=new Dictionary<string,object?>{["Ids"]=new XElement("ids",ids.Select(x=>new XElement("id",x.ToString(CultureInfo.InvariantCulture)))).ToString(SaveOptions.DisableFormatting)};
        string prelude="",origin="1=1";
        if(context.DocumentContext is not null)
        {
            if(context.DocumentId is not >0)return false;
            values["DocumentId"]=context.DocumentId;
            var prepared=DocumentReadSql.For(context.DocumentContext,values);prelude=prepared.Prelude;
            origin=$"EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({prepared.Predicate}))";
        }
        string directory=context.Kind==LookupKind.Person
            ?"""
                SELECT КодЛица AS Id
                FROM Справочники.dbo.vwЛица
                """
            :"""
                SELECT КодСотрудника AS Id
                FROM Инвентаризация.dbo.Сотрудники
                WHERE Состояние < 3
                AND AccountDisabled IS NOT NULL
                """;
        try
        {
            var rows=await database.QueryAsync<ValidationRow>("WebSelection.Validate",prelude+$$"""
                DECLARE @Input xml;
                SET @Input = CONVERT (xml, @Ids);
                SELECT CAST (CASE WHEN (
                        SELECT COUNT (*)
                        FROM Инвентаризация.dbo.Сотрудники
                        WHERE SID = SUSER_SID ()) = 1
                    AND ({{origin}})
                    AND NOT EXISTS (
                        SELECT 1
                        FROM @Input.nodes ('/ids/id') proposed (n)
                        WHERE NOT EXISTS (
                            SELECT 1
                            FROM ({{directory}}) available
                            WHERE available.Id = proposed.n.value ('.', 'int'))) THEN 1
                    ELSE 0
                    END AS bit) AS Allowed;
                """,values,token).ConfigureAwait(false);
            return rows.Count==1&&rows[0].Allowed;
        }
        catch(DatabaseFailureException error){throw new ArchiveAccessException(error.OperationId.ToString(),error.Kind==DatabaseFailureKind.Timeout);}
    }
    private sealed record ValidationRow(bool Allowed);
}
