using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>SQL2008R2 read adapter for legacy form-type and auto-payment service-contract editor handoffs.</summary>
/// <remarks>Uses original authorized views, form-present type predicate and URLs code 14. Never writes data,
/// copies form bodies or discovers production addresses. DataAccess owns connections/readers/deadlines.
/// A page has at most 100 visible rows plus one look-ahead; every read rechecks login and exact source context.</remarks>
public sealed class SqlElectronicFormCreationReader(IDatabaseExecutor database) : IElectronicFormCreationReader
{
    private const string Login = """
        DECLARE @FormActor int,@FormLanguage char(2);
        SELECT @FormActor=КодСотрудника,@FormLanguage=Язык FROM Инвентаризация.dbo.Сотрудники WHERE SID=SUSER_SID();
        IF @FormActor IS NULL RETURN;
        """;
    private const string PersonGuard = """
        IF @CurrentPerson IS NOT NULL AND NOT EXISTS(SELECT 1 FROM Справочники.dbo.vwЛица WHERE КодЛица=@CurrentPerson) RETURN;
        """;
    private const string TypeRows = """
        SELECT type.КодТипаДокумента AS TypeId,COALESCE(CASE WHEN @FormLanguage='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS Caption,
            COALESCE(type.URL,N'') AS UrlTemplate,type.Исходящий AS RequiresDirection,@FormActor AS ActorId
        FROM dbo.ТипыДокументов type WHERE type.НаличиеФормы>0
          AND COALESCE(CASE WHEN @FormLanguage='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'')<>N''
        """;
    private const string ContractRows = """
        SELECT DISTINCT contract.КодДокумента AS DocumentId,
          COALESCE(NULLIF(contract.НазваниеДокумента,N''),CASE WHEN @FormLanguage='ru' THEN type.ТипДокумента ELSE type.TypeDoc END,N'') AS Caption
        FROM dbo.vwСвязиДокументов link
          INNER JOIN dbo.vwДокументыДоговораОказанияУслуг service ON service.КодДокументаДоговораОказанияУслуг=link.КодДокументаОснования
          INNER JOIN dbo.vwДокументы source ON source.КодДокумента=link.КодДокументаВытекающего
            AND source.КодТипаДокумента=service.КодТипаДокументаОснованияАвтооплаты
          INNER JOIN dbo.vwДокументы contract ON contract.КодДокумента=service.КодДокументаДоговораОказанияУслуг
          LEFT JOIN dbo.ТипыДокументов type ON type.КодТипаДокумента=contract.КодТипаДокумента
        WHERE source.КодДокумента=@DocumentId
        """;

    /// <inheritdoc />
    public async Task<ElectronicFormTypePage?> ReadTypesAsync(int? currentPersonId, PageRequest page, CancellationToken token)
    {
        Page(page); Person(currentPersonId);
        var values = new Dictionary<string, object?>
        {
            ["CurrentPerson"] = currentPersonId,
            ["Offset"] = page.Offset,
            ["EndRow"] = checked(page.Offset + page.Size + 1)
        };
        var rows = await database.QueryAsync<TypeRow>("EForm.Types", Login + PersonGuard + """
            ;WITH Types AS (
            """ + TypeRows + """
            ),Ordered AS (SELECT *,ROW_NUMBER() OVER(ORDER BY Caption,TypeId) AS RowNumber FROM Types)
            SELECT p.TypeId,p.Caption,p.UrlTemplate,p.RequiresDirection,p.ActorId
            FROM(SELECT 1 AS Anchor) a LEFT JOIN Ordered p ON p.RowNumber>@Offset AND p.RowNumber<=@EndRow ORDER BY p.RowNumber;
            """, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var items = rows.Where(x => x.TypeId is not null).ToArray();
        return new(items.Take(page.Size).Select(x => x.Value()).ToArray(), items.Length > page.Size);
    }

    /// <inheritdoc />
    public async Task<ElectronicFormType?> ReadTypeAsync(int typeId, int? currentPersonId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(typeId); Person(currentPersonId);
        var values = new Dictionary<string, object?> { ["TypeId"] = typeId, ["CurrentPerson"] = currentPersonId };
        var rows = await database.QueryAsync<TypeRow>("EForm.Type", Login + PersonGuard + TypeRows +
            " AND type.КодТипаДокумента=@TypeId;", values, token).ConfigureAwait(false);
        return rows.SingleOrDefault()?.Value();
    }

    /// <inheritdoc />
    public async Task<ElectronicFormContractPage?> ReadContractsAsync(DocumentReadContext context, int documentId, PageRequest page, CancellationToken token)
    {
        Page(page); var values = Scope(context, documentId, out var guard);
        values["Offset"] = page.Offset; values["EndRow"] = checked(page.Offset + page.Size + 1);
        var rows = await database.QueryAsync<ContractRow>("EForm.Contracts", guard + """
            DECLARE @ChildUrl nvarchar(2048)=COALESCE((SELECT CONVERT(nvarchar(2048),URL) FROM dbo.URLs WHERE КодURL=14),N'');
            ;WITH Contracts AS (
            """ + ContractRows + """
            ),Ordered AS (SELECT *,ROW_NUMBER() OVER(ORDER BY Caption,DocumentId) AS RowNumber FROM Contracts)
            SELECT p.DocumentId,p.Caption,@ChildUrl AS UrlTemplate FROM(SELECT 1 AS Anchor) a LEFT JOIN Ordered p
              ON p.RowNumber>@Offset AND p.RowNumber<=@EndRow ORDER BY p.RowNumber;
            """, values, token).ConfigureAwait(false);
        if (rows.Count == 0) return null;
        var items = rows.Where(x => x.DocumentId is not null).ToArray();
        return new(items.Take(page.Size).Select(x => new ElectronicFormContract(x.DocumentId!.Value, x.Caption!)).ToArray(),
            items.Length > page.Size, rows[0].UrlTemplate ?? "");
    }

    /// <inheritdoc />
    public async Task<ElectronicFormContract?> ReadContractAsync(DocumentReadContext context, int documentId, int contractId, CancellationToken token)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(contractId); var values = Scope(context, documentId, out var guard);
        values["ContractId"] = contractId;
        var rows = await database.QueryAsync<ElectronicFormContract>("EForm.Contract", guard + ContractRows +
            " AND contract.КодДокумента=@ContractId;", values, token).ConfigureAwait(false);
        return rows.SingleOrDefault();
    }

    private static Dictionary<string, object?> Scope(DocumentReadContext context, int documentId, out string guard)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(documentId);
        var values = new Dictionary<string, object?> { ["DocumentId"] = documentId };
        var (prelude, filter) = DocumentReadSql.For(context, values);
        guard = Login + prelude + $"IF NOT EXISTS(SELECT 1 FROM dbo.vwДокументы d WHERE d.КодДокумента=@DocumentId AND ({filter})) RETURN;\n";
        return values;
    }
    private static void Page(PageRequest page) { if (page.Size > 100) throw new ArgumentOutOfRangeException(nameof(page)); }
    private static void Person(int? personId) { if (personId is <= 0) throw new ArgumentOutOfRangeException(nameof(personId)); }
    private sealed record TypeRow(int? TypeId, string? Caption, string? UrlTemplate, bool RequiresDirection, int ActorId)
    {
        public ElectronicFormType Value() => new(TypeId!.Value, Caption!, UrlTemplate!, RequiresDirection, ActorId);
    }
    private sealed record ContractRow(int? DocumentId, string? Caption, string? UrlTemplate);
}
