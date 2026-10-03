using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 property snapshots and one conditional metadata/person transaction; original triggers own normalization.</summary>
/// <remarks>Used only by SqlDocumentPropertyStore. Write batches run inside DataAccess's transaction with serializable
/// reads: full document/person/signature revisions and authorization ranges remain locked through commit. No DDL,
/// NOLOCK, retry or client-generated audit fields. XML is bounded structured parameter data, never executable SQL.</remarks>
internal static class DocumentPropertySql
{
    internal const string Actor = """
        DECLARE @PropertyActor int,@PropertyCommon int,@PropertyLock int;
        SELECT @PropertyActor=MIN(КодСотрудника),@PropertyCommon=MIN(КодОбщегоСотрудника)
          FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID() HAVING COUNT(*)=1;
        IF @PropertyActor IS NULL RETURN;
        """;

    /// <summary>Compensates for legacy current-employee function's NOLOCK with explicit locks on its raw dependencies.</summary>
    internal const string WriteLocks = """
        SELECT @PropertyLock=КодЗамещенияСотрудников FROM Инвентаризация.dbo.ЗамещенияСотрудников WITH(HOLDLOCK)
          WHERE КодСотрудникаЗамещающего=@PropertyActor OR КодСотрудникаЗамещающего=@PropertyCommon;
        SELECT @PropertyLock=КодРоли FROM Инвентаризация.dbo.Роли WITH(HOLDLOCK);
        SELECT @PropertyLock=КодРоли FROM Инвентаризация.dbo.РолиСотрудников WITH(HOLDLOCK)
          WHERE КодСотрудника IN(SELECT КодСотрудника FROM Инвентаризация.dbo.fn_ТекущийСотрудник());
        SELECT @PropertyLock=КодДокумента FROM dbo.Документы WITH(UPDLOCK,HOLDLOCK) WHERE КодДокумента=@DocumentId;
        SELECT @PropertyLock=КодСотрудника FROM dbo.ПраваДокументы WITH(HOLDLOCK) WHERE КодДокумента=@DocumentId;
        SELECT @PropertyLock=КодЛицаДокумента FROM dbo.ЛицаДокументов WITH(UPDLOCK,HOLDLOCK) WHERE КодДокумента=@DocumentId;
        SELECT @PropertyLock=КодПодписиДокумента FROM dbo.ПодписиДокументов WITH(HOLDLOCK) WHERE КодДокумента=@DocumentId;
        SELECT @PropertyLock=КодДокумента FROM dbo.ДокументыДанные WITH(HOLDLOCK) WHERE КодДокумента=@DocumentId;
        """;

    internal static string Allowed(DocumentReadContext context) => context is SearchLinkedPreviewContext ? "0" : context is SharedDocumentContext ? """
        CASE WHEN EXISTS(SELECT 1 FROM dbo.vwПапкиДокументовОбщийДоступ
          WHERE КодСотрудника=@SharedOwner AND КодПапкиДокументов=@SharedFolder AND Права=1) THEN 127 ELSE 0 END
        """ : "127";

    /// <summary>Shared folder ancestry/grants stay locked through a B11 write; read-only linked-search previews never write.</summary>
    internal static string AuthorityLocks(DocumentReadContext context) => context is SharedDocumentContext ? DocumentLinkSql.SharedAuthorityLocks : "";

    /// <summary>Canonical post-trigger receipt can leave the original catalog/filter by intentional edit; read permission never broadens.</summary>
    internal static string Snapshot(DocumentReadContext context, string filter, bool receipt = false, string extraColumns = "") => $"""
        SELECT TOP(2) @PropertyOutcome AS Outcome,d.КодДокумента AS DocumentId,@PropertyActor AS ActorId,
          d.КодТипаДокумента AS TypeId,d.НазваниеДокумента AS Name,d.НомерДокумента AS Number,d.ДатаДокумента AS PersistedDate,
          CONVERT(bit,d.Защищен) AS Protected,d.Описание AS Description,d.Сохранил AS SavedBy,d.Сохранено AS SavedAt,
          d.Изменил AS ModifiedBy,d.Изменено AS ModifiedAt,t.ТипАвтогенерацииНомера AS AutoNumberMode,
          CONVERT(bit,CASE WHEN EXISTS(SELECT 1 FROM dbo.ДокументыДанные data WHERE data.КодДокумента=d.КодДокумента) THEN 1 ELSE 0 END) AS HasElectronicData,
          CONVERT(bit,CASE WHEN t.NameExist=1 THEN 1 ELSE 0 END) AS HasCustomName,
          {(receipt ? $"CASE WHEN EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) THEN {Allowed(context)} ELSE 0 END" : Allowed(context))} AS AllowedFields,
          ISNULL(CONVERT(nvarchar(max),(SELECT TOP(1025) p.КодЛицаДокумента AS Id,p.КодЛица AS PersonId,p.Положение AS Position,
            p.Изменил AS ModifiedBy,p.Изменено AS ModifiedAt,
            CASE WHEN EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=p.КодДокумента AND s.Дата=p.Изменено) THEN 1 ELSE 0 END AS SignatureProtected
            FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=d.КодДокумента ORDER BY p.КодЛицаДокумента FOR XML RAW('P'),ROOT('Persons'),TYPE)),N'<Persons/>') AS PersonsXml,
          ISNULL(CONVERT(nvarchar(max),(SELECT TOP(4097) s.КодПодписиДокумента AS Id,s.КодИзображенияДокумента AS ImageId,
            s.КодСотрудника AS ActorId,s.КодСотрудникаЗА AS EmployeeForId,s.Дата AS SignedAt,s.ТипПодписи AS Kind,
            s.КодШтампа AS StampId,s.Page,s.X,s.Y,s.Zoom,s.Rotate AS Rotation
            FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=d.КодДокумента ORDER BY s.КодПодписиДокумента FOR XML RAW('S'),ROOT('Signatures'),TYPE)),N'<Signatures/>') AS SignaturesXml
          {extraColumns}
        FROM dbo.{(receipt ? "Документы" : "vwДокументы")} d JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=d.КодТипаДокумента
        WHERE d.КодДокумента=@DocumentId{(receipt ? "" : $" AND ({filter})")};
        """;

    /// <summary>Current selections include immutable derived/signed rows, so a draft cannot conceal them from country policy.</summary>
    internal const string Selections = """
        DECLARE @Input xml=CONVERT(xml,@PersonsXml);
        DECLARE @Selected table(PersonId int PRIMARY KEY);
        INSERT @Selected SELECT p.value('@Id','int') FROM @Input.nodes('/Persons/P') n(p);
        INSERT @Selected SELECT DISTINCT p.КодЛица FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=@DocumentId
          AND (p.Положение<>0 OR EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=p.КодДокумента AND s.Дата=p.Изменено))
          AND NOT EXISTS(SELECT 1 FROM @Selected x WHERE x.PersonId=p.КодЛица);
        DECLARE @Foreign bit=CASE WHEN EXISTS(SELECT 1 FROM @Selected s JOIN Справочники.dbo.vwЛица p ON p.КодЛица=s.PersonId
          WHERE p.КодТерритории>0 AND p.КодТерритории<>188) THEN 1 ELSE 0 END;
        DECLARE @Country bit=CASE WHEN (@NewType IN(2283,2070) AND @Foreign=1) OR (@NewType IN(2071,2284) AND @Foreign=0) THEN 1 ELSE 0 END;
        DECLARE @PersonsAuthorized bit=CASE WHEN EXISTS(SELECT 1 FROM @Input.nodes('/Persons/P') n(p)
          WHERE NOT EXISTS(SELECT 1 FROM Справочники.dbo.vwЛица person WHERE person.КодЛица=p.value('@Id','int'))) THEN 0 ELSE 1 END;
        """;

    /// <summary>Null-safe and binary field equality plus bidirectional EXCEPT on all captured person/signature revisions.</summary>
    internal const string Compare = """
        DECLARE @OldPersons xml=CONVERT(xml,@ExpectedPersonsXml),@OldSigns xml=CONVERT(xml,@ExpectedSignaturesXml);
        DECLARE @ExpectedPersons table(Id int,PersonId int,Position tinyint,ModifiedBy int,ModifiedAt datetime);
        INSERT @ExpectedPersons SELECT p.value('@Id','int'),p.value('@PersonId','int'),p.value('@Position','tinyint'),
          p.value('@ModifiedBy','int'),p.value('@ModifiedAt','datetime') FROM @OldPersons.nodes('/Persons/P') n(p);
        DECLARE @ExpectedSigns table(Id int,ImageId int,ActorId int,EmployeeForId int,SignedAt datetime,Kind tinyint,
          StampId int,Page int,X int,Y int,Zoom int,Rotation int);
        INSERT @ExpectedSigns SELECT p.value('@Id','int'),CASE WHEN p.exist('@ImageId')=1 THEN p.value('(@ImageId)[1]','int') END,
          p.value('@ActorId','int'),p.value('@EmployeeForId','int'),p.value('@SignedAt','datetime'),p.value('@Kind','tinyint'),
          CASE WHEN p.exist('@StampId')=1 THEN p.value('(@StampId)[1]','int') END,
          CASE WHEN p.exist('@Page')=1 THEN p.value('(@Page)[1]','int') END,
          CASE WHEN p.exist('@X')=1 THEN p.value('(@X)[1]','int') END,CASE WHEN p.exist('@Y')=1 THEN p.value('(@Y)[1]','int') END,
          CASE WHEN p.exist('@Zoom')=1 THEN p.value('(@Zoom)[1]','int') END,
          CASE WHEN p.exist('@Rotation')=1 THEN p.value('(@Rotation)[1]','int') END FROM @OldSigns.nodes('/Signatures/S') n(p);
        IF @PropertyActor<>@ExpectedActor OR NOT EXISTS(SELECT 1 FROM dbo.Документы d JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента=d.КодТипаДокумента
          WHERE d.КодДокумента=@DocumentId AND d.КодТипаДокумента=@ExpectedType
          AND CONVERT(varbinary(max),d.НазваниеДокумента)=CONVERT(varbinary(max),@ExpectedName)
          AND CONVERT(varbinary(max),d.НомерДокумента)=CONVERT(varbinary(max),@ExpectedNumber)
          AND ((d.ДатаДокумента=@ExpectedDate) OR (d.ДатаДокумента IS NULL AND @ExpectedDate IS NULL))
          AND d.Защищен=@ExpectedProtection AND CONVERT(varbinary(max),d.Описание)=CONVERT(varbinary(max),@ExpectedDescription)
          AND d.Сохранил=@ExpectedSavedBy AND d.Сохранено=@ExpectedSavedAt AND d.Изменил=@ExpectedModifiedBy AND d.Изменено=@ExpectedModifiedAt
          AND t.ТипАвтогенерацииНомера=@ExpectedAutoNumber
          AND CASE WHEN t.NameExist=1 THEN 1 ELSE 0 END=@ExpectedOriginalHasName
          AND CASE WHEN EXISTS(SELECT 1 FROM dbo.ДокументыДанные data WHERE data.КодДокумента=d.КодДокумента) THEN 1 ELSE 0 END=@ExpectedData)
          OR EXISTS(SELECT Id,PersonId,Position,ModifiedBy,ModifiedAt FROM @ExpectedPersons EXCEPT
            SELECT КодЛицаДокумента,КодЛица,Положение,Изменил,Изменено FROM dbo.ЛицаДокументов WHERE КодДокумента=@DocumentId)
          OR EXISTS(SELECT КодЛицаДокумента,КодЛица,Положение,Изменил,Изменено FROM dbo.ЛицаДокументов WHERE КодДокумента=@DocumentId EXCEPT
            SELECT Id,PersonId,Position,ModifiedBy,ModifiedAt FROM @ExpectedPersons)
          OR EXISTS(SELECT * FROM @ExpectedSigns EXCEPT SELECT КодПодписиДокумента,КодИзображенияДокумента,КодСотрудника,КодСотрудникаЗА,
            Дата,ТипПодписи,КодШтампа,Page,X,Y,Zoom,Rotate FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId)
          OR EXISTS(SELECT КодПодписиДокумента,КодИзображенияДокумента,КодСотрудника,КодСотрудникаЗА,Дата,ТипПодписи,КодШтампа,
            Page,X,Y,Zoom,Rotate FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId EXCEPT SELECT * FROM @ExpectedSigns)
          SET @PropertyOutcome=2;
        """;

    /// <summary>Final server-side permission defense for direct port calls, independent of Application preflight.</summary>
    internal const string ReadonlyGuard = """
        IF EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId) AND
          (@NewType<>@ExpectedType OR CONVERT(varbinary(max),@NewNumber)<>CONVERT(varbinary(max),@ExpectedNumber)
            OR (@NewDate IS NULL AND @ExpectedDate IS NOT NULL) OR (@NewDate IS NOT NULL AND @ExpectedDate IS NULL)
            OR @NewDate<>@ExpectedDate) SET @PropertyOutcome=3;
        IF @ExpectedData=1 AND (@NewType<>@ExpectedType OR (@ExpectedAutoNumber=2 AND
          CONVERT(varbinary(max),@NewNumber)<>CONVERT(varbinary(max),@ExpectedNumber))) SET @PropertyOutcome=3;
        IF EXISTS(SELECT 1 FROM dbo.ПодписиДокументов WHERE КодДокумента=@DocumentId AND ТипПодписи<>101) AND
          (CONVERT(varbinary(max),@NewName)<>CONVERT(varbinary(max),@ExpectedName) OR @NewProtection<>@ExpectedProtection) SET @PropertyOutcome=3;
        IF EXISTS(SELECT 1 FROM @Input.nodes('/Persons/P') n(p) JOIN dbo.ЛицаДокументов original
          ON original.КодДокумента=@DocumentId AND original.КодЛица=p.value('@Id','int')
          WHERE original.Положение<>0 OR EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s
            WHERE s.КодДокумента=original.КодДокумента AND s.Дата=original.Изменено)) SET @PropertyOutcome=3;
        """;

    internal const string Write = """
        DECLARE @Changed bit=0;
        IF @NewType<>@ExpectedType OR CONVERT(varbinary(max),@NewName)<>CONVERT(varbinary(max),@ExpectedName)
          OR CONVERT(varbinary(max),@NewNumber)<>CONVERT(varbinary(max),@ExpectedNumber)
          OR (@NewDate IS NULL AND @ExpectedDate IS NOT NULL) OR (@NewDate IS NOT NULL AND @ExpectedDate IS NULL) OR @NewDate<>@ExpectedDate
          OR @NewProtection<>@ExpectedProtection OR CONVERT(varbinary(max),@NewDescription)<>CONVERT(varbinary(max),@ExpectedDescription)
        BEGIN
          UPDATE dbo.vwДокументы SET КодТипаДокумента=@NewType,НазваниеДокумента=@NewName,НомерДокумента=@NewNumber,
            ДатаДокумента=@NewDate,Защищен=@NewProtection,Описание=@NewDescription WHERE КодДокумента=@DocumentId;
          IF @@ROWCOUNT<>1 BEGIN RAISERROR('Property write identity mismatch',16,1); RETURN; END;
          SET @Changed=1;
        END;
        DELETE p FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=@DocumentId AND p.Положение=0
          AND NOT EXISTS(SELECT 1 FROM @Selected x WHERE x.PersonId=p.КодЛица)
          AND NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=p.КодДокумента AND s.Дата=p.Изменено);
        IF @@ROWCOUNT>0 SET @Changed=1;
        INSERT dbo.ЛицаДокументов(КодДокумента,КодЛица)
          SELECT @DocumentId,x.value('@Id','int') FROM @Input.nodes('/Persons/P') input(x)
          WHERE NOT EXISTS(SELECT 1 FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=@DocumentId AND p.КодЛица=x.value('@Id','int'));
        IF @@ROWCOUNT>0 SET @Changed=1;
        SET @PropertyOutcome=CASE WHEN @Changed=1 THEN 0 ELSE 1 END;
        IF (SELECT COUNT(*) FROM dbo.ЛицаДокументов WHERE КодДокумента=@DocumentId)>1024
          BEGIN RAISERROR('Property person receipt capacity exceeded',16,1); RETURN; END;
        """;
}
