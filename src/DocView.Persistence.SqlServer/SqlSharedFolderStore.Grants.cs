using System.Globalization;
using System.Xml.Linq;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlSharedFolderStore
{
    /// <inheritdoc />
    public Task<IReadOnlyList<SharedFolderGrant>?> ReadGrantsAsync(WorkFolderKey folder,CancellationToken token)=>TranslateAsync(async()=>
    {
        var rows=await database.QueryAsync<GrantRow>("Shared.Grants",OwnerGuard(false)+GrantProjection(SharedGrantOutcome.Unchanged),
            new {OwnerId=folder.EmployeeId,folder.FolderId},token).ConfigureAwait(false);
        return rows.Count==0?null:(IReadOnlyList<SharedFolderGrant>)rows.Where(x=>x.Id is not null).Select(x=>Grant(x,folder)).ToArray();
    });
    /// <inheritdoc />
    public Task<SharedGrantReceipt> EditGrantsAsync(WorkFolderKey folder,IReadOnlyList<SharedGrantEdit> edits,CancellationToken token)=>TranslateAsync(async()=>
    {
        var xml=new XElement("Edits",edits.Select(x=>new XElement("E",new XAttribute("Recipient",x.RecipientId),
            x.Access is {} access?new XAttribute("Access",(byte)access):null,x.Original is {} original?new object[]{new XAttribute("Id",original.Id),
                new XAttribute("OriginalAccess",(byte)original.Access),new XAttribute("ModifiedBy",original.ModifiedBy),
                new XAttribute("ModifiedUtc",original.ModifiedUtc.ToString("yyyy-MM-ddTHH:mm:ss.fff",CultureInfo.InvariantCulture))}:null))).ToString(SaveOptions.DisableFormatting);
        var rows=await database.WriteAsync<GrantRow>("Shared.EditGrants",GrantWrite,
            new {OwnerId=folder.EmployeeId,folder.FolderId,Edits=xml},token).ConfigureAwait(false);
        if(rows.Count==0)return new SharedGrantReceipt(SharedGrantOutcome.Unavailable,[]);
        return new SharedGrantReceipt(rows[0].Outcome,rows.Where(x=>x.Id is not null).Select(x=>Grant(x,folder)).ToArray());
    });
    private static SharedFolderGrant Grant(GrantRow row,WorkFolderKey folder)=>new(row.Id!.Value,folder,row.RecipientId,row.RecipientName??"",(SharedFolderAccess)row.Access,row.ModifiedBy,row.ModifiedUtc);

    /// <summary>Actual SID owner guard covers DELETE too, since the original grant table has no delete authorization trigger.</summary>
    private static string OwnerGuard(bool write)=>SharedFolderSql.Actor(write)+(write?"""
        IF @Actor<>@OwnerId RETURN;
        IF NOT EXISTS(SELECT 1 FROM dbo.ПапкиДокументов WITH(UPDLOCK,HOLDLOCK) WHERE КодПапкиДокументов=@FolderId AND КодСотрудника=@OwnerId) RETURN;
        SELECT @AuthorizationLock=КодПапкиДокументовОбщегоДоступа FROM dbo.ПапкиДокументовОбщийДоступ WITH(UPDLOCK,HOLDLOCK) WHERE КодПапкиДокументов=@FolderId;

        """:"""
        IF NOT EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники WHERE КодСотрудника=@OwnerId AND SID=SUSER_SID()) RETURN;
        IF NOT EXISTS(SELECT 1 FROM dbo.vwПапкиДокументов WHERE КодПапкиДокументов=@FolderId AND КодСотрудника=@OwnerId) RETURN;

        """);

    // One sentinel distinguishes an authorized empty owner list from a denied read or confirmed all-grants delete.
    private static string GrantProjection(SharedGrantOutcome outcome)=>$"""
        SELECT TOP(10001) {(int)outcome} AS Outcome,g.КодПапкиДокументовОбщегоДоступа AS Id,g.КодСотрудника AS RecipientId,
          ISNULL(e.Сотрудник,'') AS RecipientName,g.Права AS Access,g.Изменил AS ModifiedBy,g.Изменено AS ModifiedUtc
        FROM(SELECT 1 AS Anchor) a LEFT JOIN dbo.ПапкиДокументовОбщийДоступ g ON g.КодПапкиДокументов=@FolderId
        LEFT JOIN Инвентаризация.dbo.Сотрудники e ON e.КодСотрудника=g.КодСотрудника
        ORDER BY e.Сотрудник,g.КодПапкиДокументовОбщегоДоступа;
        """;

    private static string GrantWrite=>OwnerGuard(true)+"""
        DECLARE @Input xml,@Changed int; SET @Input=CONVERT(xml,@Edits);
        DECLARE @EditsTable table(Recipient int PRIMARY KEY,Access tinyint NULL,Id int NULL,OriginalAccess tinyint NULL,ModifiedBy int NULL,ModifiedUtc datetime NULL);
        INSERT @EditsTable SELECT n.value('@Recipient','int'),n.value('(@Access)[1]','tinyint'),n.value('(@Id)[1]','int'),
          n.value('(@OriginalAccess)[1]','tinyint'),n.value('(@ModifiedBy)[1]','int'),n.value('(@ModifiedUtc)[1]','datetime') FROM @Input.nodes('/Edits/E') x(n);
        IF EXISTS(SELECT 1 FROM @EditsTable e WHERE NOT EXISTS(SELECT 1 FROM Инвентаризация.dbo.Сотрудники s WHERE s.КодСотрудника=e.Recipient))
          BEGIN SELECT 4 AS Outcome;RETURN;END;
        IF (SELECT COUNT(*) FROM dbo.ПапкиДокументовОбщийДоступ WHERE КодПапкиДокументов=@FolderId)+
          (SELECT COUNT(*) FROM @EditsTable WHERE Id IS NULL)>10000 BEGIN RAISERROR('Grant capacity exceeded',16,1);RETURN;END;
        IF EXISTS(SELECT 1 FROM @EditsTable e WHERE e.Id IS NOT NULL AND NOT EXISTS(
          SELECT 1 FROM dbo.ПапкиДокументовОбщийДоступ g WHERE g.КодПапкиДокументовОбщегоДоступа=e.Id AND g.КодПапкиДокументов=@FolderId
            AND g.КодСотрудника=e.Recipient AND g.Права=e.OriginalAccess AND g.Изменил=e.ModifiedBy AND g.Изменено=e.ModifiedUtc))
          BEGIN SELECT 2 AS Outcome;RETURN;END;
        IF EXISTS(SELECT 1 FROM @EditsTable e WHERE e.Id IS NULL AND EXISTS(SELECT 1 FROM dbo.ПапкиДокументовОбщийДоступ g WHERE g.КодПапкиДокументов=@FolderId AND g.КодСотрудника=e.Recipient))
          BEGIN SELECT 3 AS Outcome;RETURN;END;
        SET @Changed=(SELECT COUNT(*) FROM @EditsTable WHERE Id IS NULL OR Access IS NULL OR Access<>OriginalAccess);
        IF @Changed=0
        """+"BEGIN\n"+GrantProjection(SharedGrantOutcome.Unchanged)+"RETURN;END;\n"+"""
        DELETE g FROM dbo.ПапкиДокументовОбщийДоступ g INNER JOIN @EditsTable e ON e.Id=g.КодПапкиДокументовОбщегоДоступа WHERE e.Access IS NULL;
        UPDATE g SET Права=e.Access FROM dbo.ПапкиДокументовОбщийДоступ g INNER JOIN @EditsTable e ON e.Id=g.КодПапкиДокументовОбщегоДоступа
          WHERE e.Access IS NOT NULL AND e.Access<>e.OriginalAccess;
        INSERT dbo.ПапкиДокументовОбщийДоступ(КодПапкиДокументов,КодСотрудника,Права) SELECT @FolderId,Recipient,Access FROM @EditsTable WHERE Id IS NULL;
        IF EXISTS(SELECT 1 FROM @EditsTable e WHERE (e.Access IS NULL AND EXISTS(SELECT 1 FROM dbo.ПапкиДокументовОбщийДоступ g WHERE g.КодПапкиДокументов=@FolderId AND g.КодСотрудника=e.Recipient))
          OR (e.Access IS NOT NULL AND NOT EXISTS(SELECT 1 FROM dbo.ПапкиДокументовОбщийДоступ g WHERE g.КодПапкиДокументов=@FolderId AND g.КодСотрудника=e.Recipient AND g.Права=e.Access)))
          BEGIN RAISERROR('Grant receipt mismatch',16,1);RETURN;END;
        """+GrantProjection(SharedGrantOutcome.Completed);

    private sealed class GrantRow
    {
        public SharedGrantOutcome Outcome {get;set;}
        public int? Id {get;set;}
        public int RecipientId {get;set;}
        public string? RecipientName {get;set;}
        public byte Access {get;set;}
        public int ModifiedBy {get;set;}
        public DateTime ModifiedUtc {get;set;}
    }
}
