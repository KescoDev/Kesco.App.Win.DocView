namespace DocView.Persistence.SqlServer;

internal static partial class FolderRuleSql
{
    /// <summary>Compiles the same manual matcher for advisory reads and atomic writes, with captured-owner scope.</summary>
    /// <remarks>Directed bases/results frontiers are independent; mixing traversal directions would broaden links
    /// to unrelated siblings. Each authorized edge is visited once per anchor/direction. Negative is the complement
    /// including its anchor (DIV-057). Independent message EXISTS retain the manual legacy contract.</remarks>
    internal static string Apply(bool write) =>
        (write ? WorkAuthorizationSql.Write + FolderWrite : WorkAuthorizationSql.Read + FolderRead) +
        Originals + RevisionGuard + ReferenceGuard + (write ? """
            DECLARE @MembershipLock int;
            SELECT @MembershipLock=КодДокументаВРаботе FROM dbo.vwДокументыВРаботе WITH(UPDLOCK,HOLDLOCK)
                WHERE КодСотрудника=@EmployeeId;
            """ : "") + Scope + Relations + Matching + (write ? Mutation : Preview);

    private const string Scope = """
        DECLARE @SourceL int,@SourceR int;
        IF @SourceId IS NOT NULL
        BEGIN
            SELECT @SourceL=L,@SourceR=R FROM dbo.vwПапкиДокументов WITH(HOLDLOCK)
                WHERE КодПапкиДокументов=@SourceId AND КодСотрудника=@EmployeeId;
            IF @@ROWCOUNT<>1 BEGIN SELECT 2 AS Outcome; RETURN; END;
        END;
        DECLARE @Scope table(Id int PRIMARY KEY);
        IF @IncludeSubfolders=1
            INSERT @Scope SELECT КодПапкиДокументов FROM dbo.vwПапкиДокументов WITH(HOLDLOCK)
                WHERE КодСотрудника=@EmployeeId AND КодПапкиДокументов<>@FolderId
                AND (@SourceId IS NULL OR (L>=@SourceL AND R<=@SourceR));
        ELSE IF @SourceId IS NOT NULL AND @SourceId<>@FolderId INSERT @Scope VALUES(@SourceId);
        DECLARE @Types table(Id int PRIMARY KEY);
        IF @TypeId IS NOT NULL
            INSERT @Types SELECT t.КодТипаДокумента FROM dbo.ТипыДокументов t
                JOIN dbo.ТипыДокументов anchor ON anchor.КодТипаДокумента=@TypeId
                WHERE t.КодТипаДокумента=@TypeId
                OR (@TypeExpansion & 1>0 AND t.L>anchor.L AND t.R<anchor.R)
                OR (@TypeExpansion & 2>0 AND t.Parent=anchor.Parent AND
                    EXISTS(SELECT 1 FROM dbo.ТипыДокументов parent WHERE parent.КодТипаДокумента=anchor.Parent AND parent.ТипДокумента IS NULL));
        """;

    private const string Relations = """
        DECLARE @Visited table(Kind tinyint,Direction tinyint,Id int,PRIMARY KEY(Kind,Direction,Id));
        DECLARE @Frontier table(Kind tinyint,Direction tinyint,Id int,PRIMARY KEY(Kind,Direction,Id));
        DECLARE @Next table(Kind tinyint,Direction tinyint,Id int,PRIMARY KEY(Kind,Direction,Id));
        IF @RelatedDocumentId IS NOT NULL INSERT @Frontier VALUES(1,1,@RelatedDocumentId),(1,2,@RelatedDocumentId);
        IF @UnrelatedDocumentId IS NOT NULL INSERT @Frontier VALUES(2,1,@UnrelatedDocumentId),(2,2,@UnrelatedDocumentId);
        INSERT @Visited SELECT * FROM @Frontier;
        WHILE EXISTS(SELECT 1 FROM @Frontier)
        BEGIN
            DELETE @Next;
            INSERT @Next
                SELECT DISTINCT f.Kind,f.Direction,CASE WHEN f.Direction=1 THEN link.КодДокументаОснования ELSE link.КодДокументаВытекающего END
                FROM @Frontier f JOIN dbo.vwСвязиДокументов link ON
                    (f.Direction=1 AND link.КодДокументаВытекающего=f.Id) OR (f.Direction=2 AND link.КодДокументаОснования=f.Id)
                WHERE NOT EXISTS(SELECT 1 FROM @Visited v WHERE v.Kind=f.Kind AND v.Direction=f.Direction
                    AND v.Id=CASE WHEN f.Direction=1 THEN link.КодДокументаОснования ELSE link.КодДокументаВытекающего END);
            INSERT @Visited SELECT * FROM @Next;
            DELETE @Frontier; INSERT @Frontier SELECT * FROM @Next;
        END;
        """;

    private const string Matching = """
        DECLARE @Matches table(Id int PRIMARY KEY);
        INSERT @Matches SELECT DISTINCT TOP (1001) work.КодДокумента
            FROM dbo.vwДокументыВРаботе work JOIN dbo.vwДокументы doc ON doc.КодДокумента=work.КодДокумента
            WHERE work.КодСотрудника=@EmployeeId
            AND (work.КодПапкиДокументов IN(SELECT Id FROM @Scope) OR (@SourceId IS NULL AND work.КодПапкиДокументов IS NULL))
            AND ((@Mode=1 AND EXISTS(SELECT 1 FROM dbo.Сообщения m WHERE m.КодДокумента=work.КодДокумента AND m.КодСотрудникаОтправителя=work.КодСотрудника))
              OR (@Mode=2 AND EXISTS(SELECT 1 FROM dbo.Сообщения m JOIN dbo.ПолучателиСообщений p ON p.КодСообщения=m.КодСообщения
                    WHERE m.КодДокумента=work.КодДокумента AND p.КодСотрудникаПолучателя=work.КодСотрудника)))
            AND (@SenderId IS NULL OR EXISTS(SELECT 1 FROM dbo.Сообщения m JOIN dbo.ПолучателиСообщений p ON p.КодСообщения=m.КодСообщения
                WHERE m.КодДокумента=work.КодДокумента AND p.КодСотрудникаПолучателя=work.КодСотрудника AND m.КодСотрудникаОтправителя=@SenderId))
            AND (@RecipientId IS NULL OR EXISTS(SELECT 1 FROM dbo.Сообщения m JOIN dbo.ПолучателиСообщений p ON p.КодСообщения=m.КодСообщения
                WHERE m.КодДокумента=work.КодДокумента AND m.КодСотрудникаОтправителя=work.КодСотрудника AND p.КодСотрудникаПолучателя=@RecipientId))
            AND (@SignerId IS NULL OR EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=work.КодДокумента
                AND ISNULL(s.КодСотрудникаЗА,s.КодСотрудника)=@SignerId AND s.ТипПодписи<>101))
            AND (@NotSignerId IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента=work.КодДокумента
                AND ISNULL(s.КодСотрудникаЗА,s.КодСотрудника)=@NotSignerId AND s.ТипПодписи<>101))
            AND (@TypeId IS NULL OR doc.КодТипаДокумента IN(SELECT Id FROM @Types))
            AND (@PersonId IS NULL OR EXISTS(SELECT 1 FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=work.КодДокумента AND p.КодЛица=@PersonId))
            AND (@NotPersonId IS NULL OR NOT EXISTS(SELECT 1 FROM dbo.ЛицаДокументов p WHERE p.КодДокумента=work.КодДокумента AND p.КодЛица=@NotPersonId))
            AND (@RelatedDocumentId IS NULL OR EXISTS(SELECT 1 FROM @Visited v WHERE v.Kind=1 AND v.Id=work.КодДокумента))
            AND (@UnrelatedDocumentId IS NULL OR NOT EXISTS(SELECT 1 FROM @Visited v WHERE v.Kind=2 AND v.Id=work.КодДокумента))
            AND (@MessageText IS NULL OR EXISTS(SELECT 1 FROM dbo.Сообщения m WHERE m.КодДокумента=work.КодДокумента
                AND m.Сообщение LIKE '%' + Инвентаризация.dbo.fn_ReplaceKeySymbols(@MessageText) + '%'));
        IF (SELECT COUNT(*) FROM @Matches)>1000 BEGIN SELECT 8 AS Outcome; RETURN; END;
        """;

    private const string Preview = """
        DECLARE @Matched int=(SELECT COUNT(*) FROM @Matches),@Added int,@Removed int;
        SELECT @Added=COUNT(*) FROM @Matches m WHERE NOT EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w
            WHERE w.КодСотрудника=@EmployeeId AND w.КодДокумента=m.Id AND w.КодПапкиДокументов=@FolderId);
        SELECT @Removed=COUNT(*) FROM @Matches m WHERE @SourceId IS NULL AND EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w
            WHERE w.КодСотрудника=@EmployeeId AND w.КодДокумента=m.Id AND w.КодПапкиДокументов IS NULL);
        SELECT 0 AS Outcome,@Matched AS Matched,@Added AS Added,@Removed AS Removed,m.Id AS DocumentId
            FROM (SELECT 1 AS Anchor) a LEFT JOIN (SELECT TOP (100) Id FROM @Matches ORDER BY Id) m ON 1=1 ORDER BY m.Id;
        """;

    /// <summary>Captures logical transitions after original triggers; no message read marks are altered.</summary>
    private const string Mutation = """
        DECLARE @Before table(Doc int,Folder int,PRIMARY KEY(Doc,Folder));
        DECLARE @After table(Doc int,Folder int,PRIMARY KEY(Doc,Folder));
        INSERT @Before SELECT DISTINCT w.КодДокумента,ISNULL(w.КодПапкиДокументов,0) FROM dbo.vwДокументыВРаботе w JOIN @Matches m ON m.Id=w.КодДокумента
            WHERE w.КодСотрудника=@EmployeeId AND (w.КодПапкиДокументов=@FolderId OR w.КодПапкиДокументов IS NULL);
        INSERT dbo.vwДокументыВРаботе(КодДокумента,КодСотрудника,КодПапкиДокументов)
            SELECT m.Id,@EmployeeId,@FolderId FROM @Matches m WHERE NOT EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w
                WHERE w.КодСотрудника=@EmployeeId AND w.КодДокумента=m.Id AND w.КодПапкиДокументов=@FolderId);
        IF @SourceId IS NULL DELETE w FROM dbo.vwДокументыВРаботе w JOIN @Matches m ON m.Id=w.КодДокумента
            WHERE w.КодСотрудника=@EmployeeId AND w.КодПапкиДокументов IS NULL;
        IF EXISTS(SELECT 1 FROM @Matches m WHERE NOT EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w
            WHERE w.КодСотрудника=@EmployeeId AND w.КодДокумента=m.Id AND w.КодПапкиДокументов=@FolderId))
        BEGIN RAISERROR('Rule application receipt unavailable',16,1); RETURN; END;
        IF @SourceId IS NULL AND EXISTS(SELECT 1 FROM dbo.vwДокументыВРаботе w JOIN @Matches m ON m.Id=w.КодДокумента
            WHERE w.КодСотрудника=@EmployeeId AND w.КодПапкиДокументов IS NULL)
        BEGIN RAISERROR('Rule root removal receipt unavailable',16,1); RETURN; END;
        INSERT @After SELECT DISTINCT w.КодДокумента,ISNULL(w.КодПапкиДокументов,0) FROM dbo.vwДокументыВРаботе w JOIN @Matches m ON m.Id=w.КодДокумента
            WHERE w.КодСотрудника=@EmployeeId AND (w.КодПапкиДокументов=@FolderId OR w.КодПапкиДокументов IS NULL);
        DECLARE @Delta table(Doc int,Folder int,Present bit);
        INSERT @Delta SELECT a.Doc,a.Folder,1 FROM @After a WHERE NOT EXISTS(SELECT 1 FROM @Before b WHERE b.Doc=a.Doc AND b.Folder=a.Folder)
            UNION ALL SELECT b.Doc,b.Folder,0 FROM @Before b WHERE NOT EXISTS(SELECT 1 FROM @After a WHERE a.Doc=b.Doc AND a.Folder=b.Folder);
        SELECT 0 AS Outcome,(SELECT COUNT(*) FROM @Matches) AS Matched,
            (SELECT COUNT(*) FROM @Delta WHERE Present=1) AS Added,(SELECT COUNT(*) FROM @Delta WHERE Present=0) AS Removed,
            d.Doc AS DocumentId,NULLIF(d.Folder,0) AS ChangedFolderId,d.Present
            FROM (SELECT 1 AS Anchor) a LEFT JOIN @Delta d ON 1=1 ORDER BY d.Doc,d.Folder;
        """;
}
