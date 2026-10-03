namespace DocView.Persistence.SqlServer;

/// <summary>B11 raw graph range locks and bounded cycle classification; never returns hidden documents.</summary>
/// <remarks>Write batches run inside DataAccess's outer transaction. Ancestor incoming ranges and descendant outgoing
/// ranges protect paths against inserts/updates while original NOLOCK procedures run. Endpoint/cardinality/order ranges
/// and raw permission/protection/type/signature/data facts stay locked through their original trigger side effects.
/// No full graph table copy, DDL or write retry. Graph bounds are explicit technical rejection, not a truncated check.</remarks>
internal static class DocumentLinkSql
{
    internal const string Columns = """
        link.КодСвязиДокументов AS Id,link.КодДокументаОснования AS ParentId,link.КодДокументаВытекающего AS ChildId,
        link.КодПоляДокумента AS FieldId,link.ПорядокОснования AS ParentOrder,link.ПорядокВытекающего AS ChildOrder,
        link.Изменил AS ModifiedBy,link.Изменено AS ModifiedAt
        """;
    internal const string Table = """
        (Id int PRIMARY KEY,ParentId int,ChildId int,FieldId int,ParentOrder int,ChildOrder int,ModifiedBy int,ModifiedAt datetime)
        """;
    internal const string RawColumns = "КодСвязиДокументов,КодДокументаОснования,КодДокументаВытекающего,КодПоляДокумента,ПорядокОснования,ПорядокВытекающего,Изменил,Изменено";

    /// <summary>Original duplicate semantics plus all reverse paths, including cycles containing protected documents.</summary>
    internal static string Graph(bool write)
    {
        string locks = write ? "WITH(UPDLOCK,HOLDLOCK)" : "";
        return $$"""
            DECLARE @LinkCheck int=0,@WalkId int,@EdgeCount int=0;
            DECLARE @Ancestors table(Id int PRIMARY KEY,Visited bit NOT NULL DEFAULT 0);
            DECLARE @Descendants table(Id int PRIMARY KEY,Visited bit NOT NULL DEFAULT 0);
            DECLARE @Edges table(Id int PRIMARY KEY,ParentId int,ChildId int);
            INSERT @Ancestors(Id) VALUES(@ParentId); INSERT @Descendants(Id) VALUES(@ChildId);
            IF @ParentId=@ChildId SET @LinkCheck=6;
            IF @LinkCheck=0 AND EXISTS(SELECT 1 FROM dbo.СвязиДокументов {{locks}}
              WHERE КодДокументаОснования=@ParentId AND КодДокументаВытекающего=@ChildId
                AND (@FieldId IS NULL OR КодПоляДокумента=@FieldId)) SET @LinkCheck=1;
            IF @LinkCheck=0 AND EXISTS(SELECT 1 FROM dbo.СвязиДокументов {{locks}}
              WHERE КодДокументаОснования=@ChildId AND КодДокументаВытекающего=@ParentId) SET @LinkCheck=2;
            WHILE @LinkCheck=0 AND EXISTS(SELECT 1 FROM @Ancestors WHERE Visited=0)
            BEGIN
              SELECT @WalkId=MIN(Id) FROM @Ancestors WHERE Visited=0;
              UPDATE @Ancestors SET Visited=1 WHERE Id=@WalkId;
              INSERT @Edges SELECT TOP(16385-@EdgeCount) link.КодСвязиДокументов,link.КодДокументаОснования,link.КодДокументаВытекающего
                FROM dbo.СвязиДокументов link {{locks}} WHERE link.КодДокументаВытекающего=@WalkId
                AND NOT EXISTS(SELECT 1 FROM @Edges e WHERE e.Id=link.КодСвязиДокументов);
              SET @EdgeCount=(SELECT COUNT(*) FROM @Edges);
              INSERT @Ancestors(Id) SELECT DISTINCT TOP(4097) ParentId FROM @Edges WHERE ChildId=@WalkId
                AND NOT EXISTS(SELECT 1 FROM @Ancestors a WHERE a.Id=ParentId);
              IF @EdgeCount>16384 OR (SELECT COUNT(*) FROM @Ancestors)>4096 SET @LinkCheck=5;
            END;
            WHILE @LinkCheck=0 AND EXISTS(SELECT 1 FROM @Descendants WHERE Visited=0)
            BEGIN
              SELECT @WalkId=MIN(Id) FROM @Descendants WHERE Visited=0;
              UPDATE @Descendants SET Visited=1 WHERE Id=@WalkId;
              INSERT @Edges SELECT TOP(16385-@EdgeCount) link.КодСвязиДокументов,link.КодДокументаОснования,link.КодДокументаВытекающего
                FROM dbo.СвязиДокументов link {{locks}} WHERE link.КодДокументаОснования=@WalkId
                AND NOT EXISTS(SELECT 1 FROM @Edges e WHERE e.Id=link.КодСвязиДокументов);
              SET @EdgeCount=(SELECT COUNT(*) FROM @Edges);
              INSERT @Descendants(Id) SELECT DISTINCT TOP(4097) ChildId FROM @Edges WHERE ParentId=@WalkId
                AND NOT EXISTS(SELECT 1 FROM @Descendants d WHERE d.Id=ChildId);
              IF @EdgeCount>16384 OR (SELECT COUNT(*) FROM(SELECT Id FROM @Ancestors UNION SELECT Id FROM @Descendants) allNodes)>4096 SET @LinkCheck=5;
            END;
            IF @LinkCheck=0 AND EXISTS(SELECT 1 FROM @Ancestors a JOIN @Descendants d ON d.Id=a.Id) SET @LinkCheck=3;
            """;
    }

    /// <summary>Locks raw authorization and source procedure dependencies which legacy views/functions may otherwise read with NOLOCK.</summary>
    internal const string Locks = """
        SELECT @PropertyLock=КодЗамещенияСотрудников FROM Инвентаризация.dbo.ЗамещенияСотрудников WITH(HOLDLOCK)
          WHERE КодСотрудникаЗамещающего=@PropertyActor OR КодСотрудникаЗамещающего=@PropertyCommon;
        SELECT @PropertyLock=КодРоли FROM Инвентаризация.dbo.Роли WITH(HOLDLOCK);
        SELECT @PropertyLock=КодРоли FROM Инвентаризация.dbo.РолиСотрудников WITH(HOLDLOCK)
          WHERE КодСотрудника IN(SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник());
        SELECT @PropertyLock=КодДокумента FROM dbo.Документы WITH(UPDLOCK,HOLDLOCK)
          WHERE КодДокумента IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId) ORDER BY КодДокумента;
        SELECT @PropertyLock=КодСвязиДокументов FROM dbo.СвязиДокументов WITH(UPDLOCK,HOLDLOCK)
          WHERE КодДокументаОснования IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId)
             OR КодДокументаВытекающего IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId);
        SELECT @PropertyLock=КодТипаДокумента FROM dbo.ТипыДокументов WITH(HOLDLOCK);
        SELECT @PropertyLock=КодТипаДокументаОснования FROM dbo.СвязиТиповДокументов WITH(HOLDLOCK);
        SELECT @PropertyLock=КодПоляДокумента FROM dbo.ПоляДокументов WITH(HOLDLOCK);
        SELECT @PropertyLock=КодСотрудника FROM dbo.ПраваДокументы WITH(HOLDLOCK)
          WHERE КодДокумента IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId);
        SELECT @PropertyLock=КодЛицаДокумента FROM dbo.ЛицаДокументов WITH(HOLDLOCK)
          WHERE КодДокумента IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId);
        SELECT @PropertyLock=КодПодписиДокумента FROM dbo.ПодписиДокументов WITH(HOLDLOCK)
          WHERE КодДокумента IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId);
        SELECT @PropertyLock=КодДокумента FROM dbo.ДокументыДанные WITH(HOLDLOCK)
          WHERE КодДокумента IN(@RootDocumentId,@TargetDocumentId,@OtherDocumentId);
        """;

    internal const string SharedAuthorityLocks = """
        SELECT @PropertyLock=КодПапкиДокументов FROM dbo.ПапкиДокументов WITH(HOLDLOCK);
        SELECT @PropertyLock=КодПапкиДокументовОбщегоДоступа FROM dbo.ПапкиДокументовОбщийДоступ WITH(HOLDLOCK);
        """;

    internal const string ClosureLocks = """
        SELECT @PropertyLock=КодДокумента FROM dbo.Документы WITH(HOLDLOCK)
          WHERE КодДокумента IN(SELECT Id FROM @Ancestors UNION SELECT Id FROM @Descendants);
        SELECT @PropertyLock=КодСотрудника FROM dbo.ПраваДокументы WITH(UPDLOCK,HOLDLOCK)
          WHERE КодДокумента IN(SELECT Id FROM @Ancestors UNION SELECT Id FROM @Descendants);
        """;

    /// <summary>Full selected-row revision match; matching only identity or coarse datetime is insufficient.</summary>
    internal static string Compare(string prefix) => $$"""
        IF NOT EXISTS(SELECT 1 FROM dbo.СвязиДокументов WHERE КодСвязиДокументов=@{{prefix}}Id
          AND КодДокументаОснования=@{{prefix}}Parent AND КодДокументаВытекающего=@{{prefix}}Child
          AND ((КодПоляДокумента=@{{prefix}}Field) OR (КодПоляДокумента IS NULL AND @{{prefix}}Field IS NULL))
          AND ПорядокОснования=@{{prefix}}ParentOrder AND ПорядокВытекающего=@{{prefix}}ChildOrder
          AND Изменил=@{{prefix}}ModifiedBy AND Изменено=@{{prefix}}ModifiedAt)
          BEGIN SELECT 1 AS Outcome; RETURN; END;
        """;
}
