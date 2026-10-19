using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Ограниченные представления свойств SQL 2008 R2 и общие фрагменты сравнения поставщика; нормализацию выполняют исходные триггеры.</summary>
/// <remarks>Property reads/B13 receipts share detached mapping. Original metadata/person writes are separate
/// commands in SqlDocumentPropertyStore/DocumentPersonSql, without these lock fragments or an outer transaction.
/// Signature providers also preflight read-only snapshots and preserve original separate commands/receipts.
/// XML is bounded structured parameter data, never executable SQL; no DDL or client audit assignment.</remarks>
internal static class DocumentPropertySql
{
    internal const string Actor = """
        DECLARE @PropertyActor int,
        @PropertyCommon int;
        SELECT @PropertyActor = MIN (КодСотрудника),
        @PropertyCommon = MIN (КодОбщегоСотрудника)
        FROM Инвентаризация.dbo.Сотрудники
        WHERE SID = SUSER_SID ()
        HAVING COUNT (*) = 1;
        IF @PropertyActor IS NULL
        RETURN;
        """;

    internal static string Allowed(DocumentReadContext context) => context is SearchLinkedPreviewContext ? "0" : context is SharedDocumentContext ? """
        CASE WHEN EXISTS(SELECT 1 FROM dbo.vwПапкиДокументовОбщийДоступ
          WHERE КодСотрудника=@SharedOwner AND КодПапкиДокументов=@SharedFolder AND Права=1) THEN 127 ELSE 0 END
        """ : "127";

    /// <summary>Достоверная квитанция после триггеров может намеренно выйти за исходный каталог и фильтр после правки; право чтения не расширяется.</summary>
    internal static string Snapshot(DocumentReadContext context, string filter, bool receipt = false, string extraColumns = "") => $$"""
        SELECT TOP (2) @PropertyOutcome AS Outcome,
        d.КодДокумента AS DocumentId,
        @PropertyActor AS ActorId,
        d.КодТипаДокумента AS TypeId,
        d.НазваниеДокумента AS Name,
        d.НомерДокумента AS Number,
        d.ДатаДокумента AS PersistedDate,
        CONVERT (bit, d.Защищен) AS Protected,
        d.Описание AS Description,
        d.Сохранил AS SavedBy,
        d.Сохранено AS SavedAt,
        d.Изменил AS ModifiedBy,
        d.Изменено AS ModifiedAt,
        t.ТипАвтогенерацииНомера AS AutoNumberMode,
        CONVERT (bit, CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.ДокументыДанные data
                WHERE data.КодДокумента = d.КодДокумента) THEN 1
            ELSE 0
            END) AS HasElectronicData,
        CONVERT (bit, CASE WHEN t.NameExist = 1 THEN 1
            ELSE 0
            END) AS HasCustomName,
        {{(receipt ? $"CASE WHEN EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) THEN {Allowed(context)} ELSE 0 END" : Allowed(context))}} AS AllowedFields,
        ISNULL (CONVERT (nvarchar (max), (
                    SELECT TOP (1025) p.КодЛицаДокумента AS Id, p.КодЛица AS PersonId, p.Положение AS Position, p.Изменил AS ModifiedBy,
                    p.Изменено AS ModifiedAt, CASE WHEN EXISTS (
                        SELECT 1
                        FROM dbo.ПодписиДокументов s
                        WHERE s.КодДокумента = p.КодДокумента
                        AND s.Дата = p.Изменено) THEN 1
                    ELSE 0
                    END AS SignatureProtected
                    FROM dbo.ЛицаДокументов p
                    WHERE p.КодДокумента = d.КодДокумента
                    ORDER BY p.КодЛицаДокумента FOR XML RAW ('P'), ROOT ('Persons'), TYPE)), N'<Persons/>') AS PersonsXml,
        ISNULL (CONVERT (nvarchar (max), (
                    SELECT TOP (4097) s.КодПодписиДокумента AS Id, s.КодИзображенияДокумента AS ImageId, s.КодСотрудника AS ActorId,
                    s.КодСотрудникаЗА AS EmployeeForId, s.Дата AS SignedAt, s.ТипПодписи AS Kind, s.КодШтампа AS StampId,
                    s.Page, s.X, s.Y, s.Zoom, s.Rotate AS Rotation
                    FROM dbo.ПодписиДокументов s
                    WHERE s.КодДокумента = d.КодДокумента
                    ORDER BY s.КодПодписиДокумента FOR XML RAW ('S'), ROOT ('Signatures'), TYPE)), N'<Signatures/>') AS SignaturesXml {{extraColumns}}
        FROM dbo.{{(receipt ? "Документы" : "vwДокументы")}} d
        JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
        WHERE d.КодДокумента = @DocumentId{{(receipt ? "" : $" AND ({filter})")}};
        """;

    /// <summary>Текущий выбор включает неизменные производные и подписанные строки, поэтому черновик не скрывает их от правил страны.</summary>
    internal const string Selections = """
        DECLARE @Input xml = CONVERT (xml, @PersonsXml);
        DECLARE @Selected table (PersonId int PRIMARY KEY);
        INSERT @Selected
        SELECT p.value ('@Id', 'int')
        FROM @Input.nodes ('/Persons/P') n (p);
        INSERT @Selected
        SELECT DISTINCT p.КодЛица
        FROM dbo.ЛицаДокументов p
        WHERE p.КодДокумента = @DocumentId
        AND (p.Положение <> 0
            OR EXISTS (
                SELECT 1
                FROM dbo.ПодписиДокументов s
                WHERE s.КодДокумента = p.КодДокумента
                AND s.Дата = p.Изменено))
        AND NOT EXISTS (
            SELECT 1
            FROM @Selected x
            WHERE x.PersonId = p.КодЛица);
        DECLARE @Territory int = 0;
        IF @NewType IN (2283, 2070)
        SELECT TOP (1) @Territory = p.КодТерритории
        FROM Справочники.dbo.vwЛица p (NOLOCK)
        WHERE p.КодЛица IN (
            SELECT PersonId
            FROM @Selected)
        AND p.КодТерритории <> 188;
        ELSE
        IF @NewType IN (2071, 2284)
        SELECT TOP (1) @Territory = p.КодТерритории
        FROM Справочники.dbo.vwЛица p (NOLOCK)
        WHERE p.КодЛица IN (
            SELECT PersonId
            FROM @Selected)
        AND p.КодТерритории = 188;
        DECLARE @Country bit = CASE WHEN (@NewType IN (2283, 2070)
            AND ISNULL (@Territory, 0) NOT IN (0, 188))
        OR (@NewType IN (2071, 2284)
            AND ISNULL (@Territory, 0) = 0) THEN 1
        ELSE 0
        END;
        DECLARE @PersonsAuthorized bit = CASE WHEN EXISTS (
            SELECT 1
            FROM @Input.nodes ('/Persons/P') n (p)
            WHERE NOT EXISTS (
                SELECT 1
                FROM Справочники.dbo.vwЛица person
                WHERE person.КодЛица = p.value ('@Id', 'int'))) THEN 0
        ELSE 1
        END;
        """;

    /// <summary>Сравнение полей с учётом null и двоичных значений и двусторонний EXCEPT всех зафиксированных версий лиц и подписей.</summary>
    internal const string Compare = """
        DECLARE @OldPersons xml = CONVERT (xml, @ExpectedPersonsXml),
        @OldSigns xml = CONVERT (xml, @ExpectedSignaturesXml);
        DECLARE @ExpectedPersons table (Id int, PersonId int, Position tinyint, ModifiedBy int, ModifiedAt datetime);
        INSERT @ExpectedPersons
        SELECT p.value ('@Id', 'int'),
        p.value ('@PersonId', 'int'),
        p.value ('@Position', 'tinyint'),
        p.value ('@ModifiedBy', 'int'),
        p.value ('@ModifiedAt', 'datetime')
        FROM @OldPersons.nodes ('/Persons/P') n (p);
        DECLARE @ExpectedSigns table (Id int, ImageId int, ActorId int, EmployeeForId int, SignedAt datetime, Kind tinyint,
            StampId int, Page int, X int, Y int, Zoom int, Rotation int);
        INSERT @ExpectedSigns
        SELECT p.value ('@Id', 'int'),
        CASE WHEN p.exist ('@ImageId') = 1 THEN p.value ('(@ImageId)[1]', 'int')
        END,
        p.value ('@ActorId', 'int'),
        p.value ('@EmployeeForId', 'int'),
        p.value ('@SignedAt', 'datetime'),
        p.value ('@Kind', 'tinyint'),
        CASE WHEN p.exist ('@StampId') = 1 THEN p.value ('(@StampId)[1]', 'int')
        END,
        CASE WHEN p.exist ('@Page') = 1 THEN p.value ('(@Page)[1]', 'int')
        END,
        CASE WHEN p.exist ('@X') = 1 THEN p.value ('(@X)[1]', 'int')
        END,
        CASE WHEN p.exist ('@Y') = 1 THEN p.value ('(@Y)[1]', 'int')
        END,
        CASE WHEN p.exist ('@Zoom') = 1 THEN p.value ('(@Zoom)[1]', 'int')
        END,
        CASE WHEN p.exist ('@Rotation') = 1 THEN p.value ('(@Rotation)[1]', 'int')
        END
        FROM @OldSigns.nodes ('/Signatures/S') n (p);
        IF @PropertyActor <> @ExpectedActor
        OR NOT EXISTS (
            SELECT 1
            FROM dbo.Документы d
            JOIN dbo.ТипыДокументов t ON t.КодТипаДокумента = d.КодТипаДокумента
            WHERE d.КодДокумента = @DocumentId
            AND d.КодТипаДокумента = @ExpectedType
            AND CONVERT (varbinary (max), d.НазваниеДокумента) = CONVERT (varbinary (max), @ExpectedName)
            AND CONVERT (varbinary (max), d.НомерДокумента) = CONVERT (varbinary (max), @ExpectedNumber)
            AND ((d.ДатаДокумента = @ExpectedDate)
                OR (d.ДатаДокумента IS NULL
                    AND @ExpectedDate IS NULL))
            AND d.Защищен = @ExpectedProtection
            AND CONVERT (varbinary (max), d.Описание) = CONVERT (varbinary (max), @ExpectedDescription)
            AND d.Сохранил = @ExpectedSavedBy
            AND d.Сохранено = @ExpectedSavedAt
            AND d.Изменил = @ExpectedModifiedBy
            AND d.Изменено = @ExpectedModifiedAt
            AND t.ТипАвтогенерацииНомера = @ExpectedAutoNumber
            AND CASE WHEN t.NameExist = 1 THEN 1
            ELSE 0
            END = @ExpectedOriginalHasName
            AND CASE WHEN EXISTS (
                SELECT 1
                FROM dbo.ДокументыДанные data
                WHERE data.КодДокумента = d.КодДокумента) THEN 1
            ELSE 0
            END = @ExpectedData)
        OR EXISTS (
            SELECT Id, PersonId, Position, ModifiedBy, ModifiedAt
            FROM @ExpectedPersons EXCEPT
            SELECT КодЛицаДокумента, КодЛица, Положение, Изменил, Изменено
            FROM dbo.ЛицаДокументов
            WHERE КодДокумента = @DocumentId)
        OR EXISTS (
            SELECT КодЛицаДокумента, КодЛица, Положение, Изменил, Изменено
            FROM dbo.ЛицаДокументов
            WHERE КодДокумента = @DocumentId EXCEPT
            SELECT Id, PersonId, Position, ModifiedBy, ModifiedAt
            FROM @ExpectedPersons)
        OR EXISTS (
            SELECT *
            FROM @ExpectedSigns EXCEPT
            SELECT КодПодписиДокумента, КодИзображенияДокумента, КодСотрудника, КодСотрудникаЗА, Дата, ТипПодписи, КодШтампа,
            Page, X, Y, Zoom, Rotate
            FROM dbo.ПодписиДокументов
            WHERE КодДокумента = @DocumentId)
        OR EXISTS (
            SELECT КодПодписиДокумента, КодИзображенияДокумента, КодСотрудника, КодСотрудникаЗА, Дата, ТипПодписи, КодШтампа,
            Page, X, Y, Zoom, Rotate
            FROM dbo.ПодписиДокументов
            WHERE КодДокумента = @DocumentId EXCEPT
            SELECT *
            FROM @ExpectedSigns) SET @PropertyOutcome = 2;
        """;

}
