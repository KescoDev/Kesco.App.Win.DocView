namespace DocView.Persistence.SqlServer;

/// <summary>Постоянные операторы создания, чтения, обновления и удаления SQL 2008 R2 из проверенного прежнего контракта полей правил.</summary>
/// <remarks>The provider owns SQL mapping, including Cyrillic varchar round-trip, read-only revision checks and
/// original trigger receipts. DataAccess alone owns execution. Never interpolate an input field name.</remarks>
internal static partial class FolderRuleSql
{
    // Tuple names are a private allowlist shared by projections, XML revision parsing and duplicate checks.
    private static readonly (string Name, string Column, string Type, bool Nullable)[] Fields =
    [
        ("Name", "Описание", "nvarchar(300)", false), ("Mode", "Режим", "tinyint", false),
        ("TypeExpansion", "РежимПоискаТипов", "tinyint", false),
        ("SenderId", "КодСотрудникаОтправителя", "int", true), ("RecipientId", "КодСотрудникаПолучателя", "int", true),
        ("SignerId", "КодСотрудникаПодписавшего", "int", true), ("TypeId", "КодТипаДокумента", "int", true),
        ("PersonId", "КодЛица", "int", true), ("RelatedDocumentId", "КодДокумента", "int", true),
        ("MessageText", "Сообщение", "nvarchar(300)", true), ("NotSignerId", "КодСотрудникаНеПодписавшего", "int", true),
        ("NotPersonId", "КодОтсутствующегоЛица", "int", true), ("UnrelatedDocumentId", "КодДокументаНеСвязаного", "int", true)
    ];
    private static string Projection => "r.КодПравилаПапкиДокументов AS Id," +
        string.Join(",", Fields.Select(x => $"r.{x.Column} AS {x.Name}")) + ",r.Изменил AS ModifiedBy,r.Изменено AS ModifiedUtc";

    private const string FolderRead = """
        IF NOT EXISTS (
            SELECT 1
            FROM dbo.vwПапкиДокументов
            WHERE КодПапкиДокументов = @FolderId
            AND КодСотрудника = @EmployeeId)
        RETURN;
        """;
    /// <summary>Использует единственную опорную строку, различая видимую пустую страницу и недоступное назначение.</summary>
    internal static string Read => WorkAuthorizationSql.Read + FolderRead + """
        ;
        WITH Ordered AS (
            SELECT *, ROW_NUMBER () OVER (
                ORDER BY Описание, КодПравилаПапкиДокументов) AS N
            FROM dbo.vwПравилаПапкиДокументов
            WHERE КодПапкиДокументов = @FolderId)
        SELECT 0 AS Outcome,
        """ + Projection + " FROM (SELECT 1 AS Anchor) a LEFT JOIN Ordered r ON r.N>@Offset AND r.N<=@EndRow ORDER BY r.N;";

    /// <summary>Сравнивает null и байты текста, чтобы одновременная правка регистра и пробелов не исчезала при сортировке без учёта регистра.</summary>
    private static string Comparable(string value, string type) => type.StartsWith("nvarchar", StringComparison.Ordinal)
        ? $"CONVERT(varbinary(600),CONVERT(nvarchar(300),{value}))" : value;
    private static string EqualDefinition(string left, string right, bool parameters = false, bool includeName = true, bool exactText = true) =>
        "NOT EXISTS(SELECT " + string.Join(",", Fields.Where(x => includeName || x.Name != "Name")
            .Select(x => Compared(left + x.Column, x.Type, exactText))) + " EXCEPT SELECT " +
        string.Join(",", Fields.Where(x => includeName || x.Name != "Name")
            .Select(x => Compared((parameters ? "@" : right) + x.Name, x.Type, exactText))) + ")";
    private static string Compared(string value, string type, bool exactText) => !exactText && type.StartsWith("nvarchar", StringComparison.Ordinal)
        ? $"CONVERT(nvarchar(300),{value}) COLLATE Cyrillic_General_CI_AS" : Comparable(value, type);

    private static string Originals => """
        DECLARE @Xml xml = CONVERT (xml, @Originals);
        DECLARE @Original table (Id int PRIMARY KEY,
        """ +
        string.Join(",", Fields.Select(x => x.Name + " " + x.Type + (x.Nullable ? " NULL" : " NOT NULL"))) +
        ",ModifiedBy int,ModifiedUtc datetime); INSERT @Original SELECT n.value('(Id/text())[1]','int')," +
        string.Join(",", Fields.Select(x => (x.Nullable ? $"CASE WHEN n.exist('{x.Name}')=1 THEN " : "") +
            (x.Type.StartsWith("nvarchar", StringComparison.Ordinal) ?
                $"CONVERT(nvarchar(300),n.value('xs:base64Binary(({x.Name}/text())[1])','varbinary(600)'))" :
                $"n.value('({x.Name}/text())[1]','{x.Type}')") + (x.Nullable ? " ELSE NULL END" : ""))) +
        ",n.value('(ModifiedBy/text())[1]','int'),CONVERT(datetime,n.value('(ModifiedUtc/text())[1]','nvarchar(40)'),126) FROM @Xml.nodes('/rules/rule') x(n);";

    private static string RevisionGuard => """
        IF EXISTS (
            SELECT 1
            FROM @Original o
            WHERE NOT EXISTS (
                SELECT 1
                FROM dbo.vwПравилаПапкиДокументов r
                WHERE r.КодПравилаПапкиДокументов = o.Id
                AND r.КодПапкиДокументов = @FolderId))
        BEGIN
            SELECT 2 AS Outcome;
            RETURN;
        END;
        IF EXISTS (
            SELECT 1
            FROM @Original o
            JOIN dbo.vwПравилаПапкиДокументов r ON r.КодПравилаПапкиДокументов = o.Id
            WHERE NOT (
        """ +
        EqualDefinition("r.", "o.") + " AND r.Изменил=o.ModifiedBy AND r.Изменено=o.ModifiedUtc)) BEGIN SELECT 3 AS Outcome; RETURN; END;";

    private static string EncodingGuard => string.Join("\n", new[] { "Name", "MessageText" }.Select(name =>
        $$"""
            IF @{{name}} IS NOT NULL
            AND CONVERT (varbinary (max), @{{name}}) <> CONVERT (varbinary (max), CONVERT (nvarchar (300), CONVERT (varchar (300),
                        @{{name}} COLLATE Cyrillic_General_CI_AS)))
            BEGIN
                SELECT 6 AS Outcome;
                RETURN;
            END;
            """));

    private const string ReferenceGuard = """
        IF (@SenderId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @SenderId))
        OR (@RecipientId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @RecipientId))
        OR (@SignerId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @SignerId))
        OR (@NotSignerId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Инвентаризация.dbo.Сотрудники
                WHERE КодСотрудника = @NotSignerId))
        OR (@TypeId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.ТипыДокументов
                WHERE КодТипаДокумента = @TypeId))
        OR (@PersonId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Справочники.dbo.vwЛица
                WHERE КодЛица = @PersonId))
        OR (@NotPersonId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM Справочники.dbo.vwЛица
                WHERE КодЛица = @NotPersonId))
        OR (@RelatedDocumentId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы
                WHERE КодДокумента = @RelatedDocumentId))
        OR (@UnrelatedDocumentId IS NOT NULL
            AND NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументы
                WHERE КодДокумента = @UnrelatedDocumentId))
        BEGIN
            SELECT 7 AS Outcome;
            RETURN;
        END;
        """;

    /// <summary>Рекомендательные проверки версии и конфликта без блокировок, записи и полномочий на последующую команду.</summary>
    internal static string SavePreflight => WorkAuthorizationSql.Read + FolderRead + Originals + RevisionGuard + EncodingGuard + ReferenceGuard + """
        IF EXISTS (
            SELECT 1
            FROM dbo.vwПравилаПапкиДокументов r
            WHERE r.КодПапкиДокументов = @FolderId
            AND (@Id IS NULL
                OR r.КодПравилаПапкиДокументов <> @Id)
            AND r.Описание = @Name COLLATE Cyrillic_General_CI_AS)
        BEGIN
            SELECT 4 AS Outcome;
            RETURN;
        END;
        """ + """
            IF EXISTS (
                SELECT 1
                FROM dbo.vwПравилаПапкиДокументов r
                WHERE r.КодПапкиДокументов = @FolderId
                AND (@Id IS NULL
                    OR r.КодПравилаПапкиДокументов <> @Id)
                AND 
            """ +
        EqualDefinition("r.", "", true, false, false) + ") BEGIN SELECT 5 AS Outcome; RETURN; END;" +
        """
            IF @Id IS NOT NULL
            AND EXISTS (
                SELECT 1
                FROM dbo.vwПравилаПапкиДокументов r
                WHERE r.КодПравилаПапкиДокументов = @Id
                AND 
            """ +
        EqualDefinition("r.", "", true) + ") BEGIN SELECT 1 AS Outcome," + Projection +
        " FROM dbo.vwПравилаПапкиДокументов r WHERE r.КодПравилаПапкиДокументов=@Id; RETURN; END;" +
        "SELECT 0 AS Outcome;";

    /// <summary>Исходный INSERT тринадцати полей; дополнительное чтение идентификатора даёт только кандидата для независимой квитанции.</summary>
    internal static string Insert => """
        INSERT INTO vwПравилаПапкиДокументов (КодПапкиДокументов,
        """ +
        string.Join(",", Fields.Select(x => x.Column)) + ") VALUES(@FolderId," + string.Join(",", Fields.Select(x => "@" + x.Name)) +
        "); SELECT SCOPE_IDENTITY() AS CandidateId;";

    /// <summary>Исходный UPDATE только по ID без присваивания папки и аудита и без условного предиката версии.</summary>
    internal static string Update => "UPDATE vwПравилаПапкиДокументов SET " +
        string.Join(",", Fields.Select(x => x.Column + "=@" + x.Name)) + " WHERE КодПравилаПапкиДокументов=@Id; SELECT 1 AS Responded;";

    /// <summary>Исходный DALC.Delete, отдельно выполняемый для каждого зафиксированного фактического идентификатора.</summary>
    internal const string DeleteOne = """
        DELETE
        FROM vwПравилаПапкиДокументов
        WHERE КодПравилаПапкиДокументов = @ID;
        SELECT 1 AS Responded;
        """;

    /// <summary>Отклоняет уже устаревший зафиксированный выбор без обещания атомарности между проверкой и удалением.</summary>
    internal static string DeletePreflight => WorkAuthorizationSql.Read + FolderRead + Originals + RevisionGuard + "SELECT 0 AS Outcome;";

    /// <summary>Разрешённая квитанция фактического идентификатора с опорой для различения отсутствия и потери доступа к папке или исполнителю.</summary>
    internal static string Receipt => WorkAuthorizationSql.Read + FolderRead + "SELECT 0 AS Outcome," + Projection +
        " FROM(SELECT 1 AS Anchor) a LEFT JOIN dbo.vwПравилаПапкиДокументов r ON r.КодПравилаПапкиДокументов=@Id AND r.КодПапкиДокументов=@FolderId;";

    /// <summary>Окончательная проверка разрешённого отсутствия всей нормально подтверждённой последовательности удалений.</summary>
    internal static string DeleteReceipt => WorkAuthorizationSql.Read + FolderRead + Originals +
        """
            SELECT 0 AS Outcome,
            COUNT (*) AS Deleted
            FROM dbo.vwПравилаПапкиДокументов r
            JOIN @Original o ON o.Id = r.КодПравилаПапкиДокументов;
            """;
}
