using System.Xml.Linq;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Совместимая с SQL 2008 R2 реализация найденного текущего оператора и атомарной замены.</summary>
/// <remarks>DataAccess owns every connection/transaction. One locked employee row serializes new-client mutations
/// even when the found set is empty. Legacy clients do not share that protocol: cross-client concurrency still needs
/// production validation. Existing views/INSTEAD OF INSERT retain SID authorization and deduplication; no DDL.
/// Candidate IDs are XML parameters, not interpolated SQL. Stored results stay in SQL; only one count/page is materialized.</remarks>
public sealed class SqlFoundSearchStore(ITransactionalDatabaseExecutor database) : IFoundSearchStore, IFoundResultEditor
{
    /// <inheritdoc />
    public Task<FoundSearchReceipt?> RemoveAsync(int documentId, CancellationToken token) => Translate<FoundSearchReceipt?>(async () =>
    {
        var rows = await database.WriteAsync<FoundSearchReceipt>("Found.Remove", $$"""
            DECLARE @Employee int;
            SELECT @Employee = MIN (КодСотрудника)
            FROM Инвентаризация.dbo.Сотрудники WITH (UPDLOCK, HOLDLOCK)
            WHERE SID = SUSER_SID ()
            HAVING COUNT (*) = 1;
            IF @Employee IS NULL
            RETURN;
            DELETE f
            FROM dbo.vwДокументыНайденные f
            WHERE f.КодСотрудника = @Employee
            AND f.КодДокумента = @DocumentId
            AND EXISTS (
                SELECT 1
                FROM dbo.vwДокументы d
                WHERE d.КодДокумента = f.КодДокумента);
            SELECT (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные
                WHERE КодСотрудника = @Employee) AS Count,
            (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные f
                WHERE f.КодСотрудника = @Employee
                AND {{MissingContent("f.КодДокумента")}}) AS MissingContentCount,
            (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные f
                WHERE f.КодСотрудника = @Employee
                AND {{SignatureWithoutForm("f.КодДокумента")}}) AS SignatureWithoutFormCount;
            """, new { DocumentId = documentId }, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });
    /// <inheritdoc />
    public Task<FoundSearchReceipt?> SearchAsync(FoundIdSearch request, CancellationToken token) =>
        SearchCriteriaAsync(new([new DocumentIdsCriterion(request.DocumentIds)], request.Mode), token);

    /// <inheritdoc />
    public Task<FoundSearchReceipt?> SearchCriteriaAsync(FoundCriteriaSearch request, CancellationToken token) => Translate<FoundSearchReceipt?>(async () =>
    {
        await EnsureHierarchyAsync(request, token).ConfigureAwait(false);
        var (declarations, predicate, parameters) = Compile(request);
        var rows = await database.WriteAsync<FoundSearchReceipt>("Found.Search", $$"""
            DECLARE @Employee int;
            SELECT @Employee = MIN (КодСотрудника)
            FROM Инвентаризация.dbo.Сотрудники WITH (UPDLOCK, HOLDLOCK)
            WHERE SID = SUSER_SID ()
            HAVING COUNT (*) = 1;
            IF @Employee IS NULL
            RETURN;
            {{declarations}}
            DECLARE @Matches TABLE (Id int PRIMARY KEY);
            INSERT @Matches (Id)
            SELECT DISTINCT d.КодДокумента
            FROM dbo.vwДокументы d
            WHERE {{predicate}};
            IF @Mode = 0
            DELETE dbo.vwДокументыНайденные
            WHERE КодСотрудника = @Employee;
            ELSE
            IF @Mode = 1
            DELETE f
            FROM dbo.vwДокументыНайденные f
            WHERE f.КодСотрудника = @Employee
            AND NOT EXISTS (
                SELECT 1
                FROM @Matches m
                WHERE m.Id = f.КодДокумента);
            IF @Mode IN (0, 2)
            INSERT dbo.vwДокументыНайденные (КодДокумента)
            SELECT m.Id
            FROM @Matches m
            WHERE NOT EXISTS (
                SELECT 1
                FROM dbo.vwДокументыНайденные f
                WHERE f.КодСотрудника = @Employee
                AND f.КодДокумента = m.Id);
            SELECT (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные
                WHERE КодСотрудника = @Employee) AS Count,
            (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные f
                WHERE f.КодСотрудника = @Employee
                AND {{MissingContent("f.КодДокумента")}}) AS MissingContentCount,
            (
                SELECT COUNT (*)
                FROM dbo.vwДокументыНайденные f
                WHERE f.КодСотрудника = @Employee
                AND {{SignatureWithoutForm("f.КодДокумента")}}) AS SignatureWithoutFormCount;
            """, parameters, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    });

    /// <summary>Перед записью проверяет только запрошенные зависимости прежней иерархии; отсутствующие представления не расширяют запрос.</summary>
    /// <remarks>The imported stand lacks these two views. Do not invent a replacement hierarchy, alter schema,
    /// or silently drop the filter. Ordinary searches make no capability query.</remarks>
    internal async Task EnsureHierarchyAsync(FoundCriteriaSearch request, CancellationToken token)
    {
        var messages = request.Criteria.OfType<MessageSearchCriterion>();
        bool managers = messages.Any(x => x.ManagersExcluding.HasValue), subordinates = messages.Any(x => x.SubordinatesExcluding.HasValue);
        if (!managers && !subordinates) return;
        var rows = await database.QueryAsync<int>("Found.MessageHierarchyCapability", """
            SELECT
                CASE
                    WHEN (

                        @Managers = 0
                        OR
                        OBJECT_ID(
                            N'Инвентаризация.dbo.vwРуководители',
                            N'V'
                        ) IS NOT NULL

                    )
                    AND (

                        @Subordinates = 0
                        OR
                        OBJECT_ID(
                            N'Инвентаризация.dbo.vwПодчинённые',
                            N'V'
                        ) IS NOT NULL

                    ) THEN 1
                ELSE
                    0
                END;
            """, new { Managers = managers, Subordinates = subordinates }, token).ConfigureAwait(false);
        if (rows.Single() != 1) throw new FoundSearchDependencyException();
    }

    /// <summary>Формирует только замкнутый типизированный набор условий; значения параметров не становятся текстом и идентификаторами SQL.</summary>
    /// <remarks>XML ID parameters avoid SQL2008R2's scalar-parameter limit. Date bounds retain legacy half-open days.
    /// All matches remain server-side within the same transaction as result replacement; SQL authorization stays in vwДокументы.</remarks>
    internal static (string Declarations, string Predicate, Dictionary<string, object?> Parameters) Compile(FoundCriteriaSearch request)
    {
        var declarations = new List<string>(); var predicates = new List<string>();
        var parameters = new Dictionary<string, object?> { ["Mode"] = (int)request.Mode };
        var imageCriteria = request.Criteria.Where(ImageMetadataSearchSql.IsMember).ToArray();
        if (imageCriteria.Length > 0) predicates.Add(ImageMetadataSearchSql.Compile(imageCriteria,parameters));
        for (int i = 0; i < request.Criteria.Count; i++)
        {
            if (ImageMetadataSearchSql.IsMember(request.Criteria[i])) continue;
            string key = "C" + i;
            switch (request.Criteria[i])
            {
                case DocumentIdsCriterion ids when ids.RequireAll && ids.Ids.Count > 1:
                    predicates.Add("1=0"); break;
                case DocumentIdsCriterion ids:
                    parameters[key] = new XElement("ids", ids.Ids.Select(id => new XElement("id", id))).ToString(SaveOptions.DisableFormatting);
                    declarations.Add($$"""
                        DECLARE @Ids{{i}} xml = CONVERT (xml, @{{key}});
                        """);
                    predicates.Add($"d.КодДокумента IN (SELECT x.n.value('.','int') FROM @Ids{i}.nodes('/ids/id') x(n))");
                    break;
                case DocumentDateCriterion { Missing: true }:
                    predicates.Add("d.ДатаДокумента IS NULL"); break;
                case DocumentDateCriterion date:
                    if (date.From is { } from) { parameters[key + "From"] = from; predicates.Add($"d.ДатаДокумента>=@{key}From"); }
                    if (date.Until is { } until) { parameters[key + "Until"] = until; predicates.Add($"d.ДатаДокумента<@{key}Until"); }
                    break;
                case MessageSearchCriterion message:
                    predicates.Add(MessageSearchSql.Compile(message, key, parameters));
                    break;
                case SignatureSearchCriterion signature:
                    predicates.Add(SignatureSearchSql.Compile(signature, key, parameters));
                    break;
                case PersonSearchCriterion person:
                    predicates.Add(PersonSearchSql.Compile(person, key, parameters));
                    break;
                case DocumentRelationCriterion or LinkedDocumentTypeCriterion:
                    predicates.Add(DocumentLinkSearchSql.Compile(request.Criteria[i], key, declarations, parameters));
                    break;
                case RecordedEditorCriterion or FormAmountCriterion or PaymentDateCriterion or ContractCuratorCriterion or AccountingDocumentCriterion or AccountingPostingCriterion or FinancialOperationCriterion:
                    predicates.Add(FormAndFinancialSearchSql.Compile(request.Criteria[i], key, parameters));
                    break;
                case DocumentWorkCriterion work:
                    if (work.EmployeeId is { } employeeId) parameters[key] = employeeId;
                    predicates.Add($"EXISTS (SELECT 1 FROM dbo.vwДокументыВРаботе w WHERE w.КодДокумента=d.КодДокумента AND w.КодСотрудника={(work.EmployeeId.HasValue ? "@" + key : "@Employee")})");
                    break;
                case DocumentTextCriterion text:
                    predicates.Add(DocumentTextSearchSql.Compile(text, key, declarations, parameters));
                    break;
                case DocumentCompletionCriterion completion:
                    predicates.Add(DocumentCompletionSearchSql.Compile(completion, key, declarations, parameters));
                    break;
                case FreeSearchCriterion free:
                    predicates.Add(FreeSearchSql.Compile(free, key, declarations, parameters));
                    break;
                case DocumentDescriptionCriterion description:
                    predicates.Add(DescriptionSearchSql.Compile(description, key, declarations, parameters));
                    break;
                case DocumentTypeCriterion type:
                    predicates.Add(DocumentTypeSearchSql.Compile(type, key, declarations, parameters));
                    break;
                case PrintedFormCriterion form:
                    predicates.Add(PrintedFormSearchSql.Compile(form, key, parameters));
                    break;
                case ImageStorageCriterion storage:
                    predicates.Add(ImageStorageSearchSql.Compile(storage, key, parameters));
                    break;
                case IncomingFaxCriterion:
                    // Восстанавливаем отключённый критерий прежней системы без отсутствующей зависимости vwlogFax.
                    // Сопоставление разрешённых изображений включает фильтр доступа этого представления. Статус не ограничивался.
                    predicates.Add("""
                        EXISTS(SELECT 1 FROM dbo.vwИзображенияДокументов image
                        INNER JOIN dbo.Факсы_ИзображенияДокументов link ON link.КодИзображенияДокумента=image.КодИзображенияДокумента
                        INNER JOIN dbo.[log] fax ON fax.КодФакса=link.КодФакса
                        WHERE image.КодДокумента=d.КодДокумента AND fax.Direction=1)
                        """);
                    break;
                case DocumentContentCriterion content:
                    string view = content.Kind == DocumentContentKind.ElectronicForm ? "vwДокументыДанные" : "vwИзображенияДокументов";
                    predicates.Add($"{(content.Exists ? "" : "NOT ")}EXISTS(SELECT 1 FROM dbo.{view} content WHERE content.КодДокумента=d.КодДокумента)");
                    break;
                case ImageDistributionCriterion distribution:
                    predicates.Add(DistributionSearchSql.Compile(distribution, key, declarations, parameters));
                    break;
                default: throw new ArgumentException("Unsupported typed criterion.", nameof(request));
            }
        }
        return (string.Join('\n', declarations), predicates.Count == 0 ? "1=1" : string.Join(" AND ", predicates), parameters);
    }

    /// <inheritdoc />
    public Task<FoundDocumentPage> ReadAsync(PageRequest page, CancellationToken token) => Translate(async () =>
    {
        var rows = await database.QueryAsync<FoundRow>("Found.Read", $$"""
            ;
            WITH Found AS (
                SELECT КодДокумента AS DocumentId, CASE WHEN ISNULL (НазваниеДокумента, '') = '' THEN ТипДокумента
                ELSE НазваниеДокумента
                END AS Title, ТипДокумента AS TypeName, НомерДокумента AS Number, ДатаДокумента AS DocumentDate, ROW_NUMBER () OVER (
                    ORDER BY КодДокумента) AS RowNumber
                FROM dbo.vwДокументыНайденныеСписок)
            SELECT DocumentId,
            Title,
            TypeName,
            Number,
            DocumentDate,
            CAST (CASE WHEN {{MissingContent("DocumentId")}} THEN 1
                ELSE 0
                END AS bit) AS ContentMissing,
            CAST (CASE WHEN {{SignatureWithoutForm("DocumentId")}} THEN 1
                ELSE 0
                END AS bit) AS SignatureWithoutForm
            FROM Found
            WHERE RowNumber > @Offset
            AND RowNumber <= @End
            ORDER BY RowNumber;
            """, new { page.Offset, End = page.Offset + page.Size + 1 }, token).ConfigureAwait(false);
        return new FoundDocumentPage(rows.Take(page.Size).Select(r => new FoundDocument(r.DocumentId, r.Title, r.TypeName, r.Number, r.DocumentDate)
            { ContentMissing = r.ContentMissing, SignatureWithoutForm = r.SignatureWithoutForm }).ToArray(), rows.Count > page.Size);
    });

    /// <summary>Проверяет физическое наличие содержимого только идентификаторов, уже выбранных разрешённым представлением документов.</summary>
    /// <remarks>Base-table EXISTS avoids confusing content-view filtering with corruption; no contents are returned.
    /// Never call for unverified input IDs. A missing main-image pointer or file is a different failure.</remarks>
    internal static string MissingContent(string authorizedId) => $"""
        NOT EXISTS(SELECT 1 FROM dbo.ДокументыДанные e WHERE e.КодДокумента={authorizedId})
        AND NOT EXISTS(SELECT 1 FROM dbo.ИзображенияДокументов i WHERE i.КодДокумента={authorizedId})
        """;

    /// <summary>Проверка физического наличия формы в области разрешённых идентификаторов, как MissingContent.</summary>
    /// <remarks>Only a document-level type-1 completion signature refers to the electronic form here.
    /// Image annulment, ordinary signatures and stamps do not satisfy this diagnostic.</remarks>
    internal static string SignatureWithoutForm(string authorizedId) => $"""
        NOT EXISTS(SELECT 1 FROM dbo.ДокументыДанные e WHERE e.КодДокумента={authorizedId})
        AND EXISTS(SELECT 1 FROM dbo.ПодписиДокументов s WHERE s.КодДокумента={authorizedId}
            AND s.ТипПодписи=1 AND s.КодИзображенияДокумента IS NULL)
        """;

    /// <summary>Представление поставщика отделяет создание Dapper от переносимой модели результата.</summary>
    private sealed record FoundRow(int DocumentId, string Title, string TypeName, string Number, DateTime? DocumentDate,
        bool ContentMissing, bool SignatureWithoutForm);

    /// <summary>Сохраняет признак неопределённой фиксации исполнителя, не передавая исключения поставщика представлению.</summary>
    private static async Task<T> Translate<T>(Func<Task<T>> action)
    {
        try { return await action().ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new FoundSearchException(error.OperationId, error.CommitOutcomeUnknown); }
    }
}
