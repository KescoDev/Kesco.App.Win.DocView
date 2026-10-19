using System.Collections.Immutable;
using System.Data;
using DocView.Application;
using DocView.DataAccess;
using DocView.Domain;

namespace DocView.Persistence.SqlServer;

public sealed partial class SqlCatalogStore
{
    /// <summary>Читает полный ограниченный исходный результат непосредственных потомков; из поставщика выходят только запрошенные видимые строки.</summary>
    /// <remarks>Original order/captions/settings filters are server-owned. Read-only before/after checks discard
    /// stale observations without claiming atomic authority or reverting possible original initialization.</remarks>
    private async Task<IReadOnlyList<CatalogNode>> OriginalChildrenAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token)
    {
        var rows = await OriginalRowsAsync<OriginalNodeRow>("Catalog.Children", "sp_TreeSubNodes", path, preferences, 4096, token).ConfigureAwait(false);
        var result = new List<CatalogNode>(rows.Count);
        foreach (var row in rows)
        {
            if (row.Key is null || row.Text?.Length > 1000 || row.Type is < 100 or > 104 || row.SubNodes is not (0 or 1))
                throw new InvalidDataException("Invalid original catalog node.");
            var key = CatalogPath.Parse(row.Key);
            if (!preferences.Accepts(key) || key == path || key == CatalogPath.Root) throw new InvalidDataException("Invalid original catalog child path.");
            var kind = row.Type switch
            {
                100 => CatalogNodeKind.SynonymGroup,
                101 => CatalogNodeKind.Type,
                102 => CatalogNodeKind.Organization,
                103 => CatalogNodeKind.Person,
                _ => CatalogNodeKind.NoPerson
            };
            if (key.PersonId == 0 && key.Segments[^1].Axis == CatalogAxis.Person)
                kind = preferences.CurrentOrganizationId is null ? CatalogNodeKind.NoPerson : CatalogNodeKind.Internal;
            result.Add(new(key, row.Text ?? "", kind, row.SubNodes == 1));
        }
        if (result.Select(x => x.Path).Distinct().Count() != result.Count) throw new InvalidDataException("Duplicate original catalog child.");
        return result.AsReadOnly();
    }

    /// <summary>Выполняет неизменный RPC метаданных с единственным исходным путём VarChar и независимыми проверками текущего контекста.</summary>
    private async Task<IReadOnlyList<T>> OriginalRowsAsync<T>(string operation, string procedure, CatalogPath path,
        CatalogPreferences preferences, int maximumRows, CancellationToken token)
    {
        if (database is not IOriginalCatalogQueryExecutor commands)
            throw new NotSupportedException("Original catalog query capability unavailable.");
        await CheckOriginalReadContextAsync(path, preferences, token).ConfigureAwait(false);
        var rows = await commands.ReadCatalogProcedureAsync<T>(operation, procedure,
            ImmutableArray.Create(new DatabaseProcedureParameter("@Path", SqlDbType.VarChar, path.Value)), maximumRows, token).ConfigureAwait(false);
        try { await CheckOriginalReadContextAsync(path, preferences, token).ConfigureAwait(false); }
        catch (DatabaseFailureException error) { throw new CatalogAccessException(error.OperationId, true); }
        catch (CatalogAccessException error) { throw new CatalogAccessException(error.OperationId, true); }
        catch (OperationCanceledException) { throw new CatalogAccessException(Guid.NewGuid(), true); }
        return rows;
    }

    /// <summary>Проверяет зафиксированные настройки и единственного текущего пользователя; без блокировок, инициализации, аудита и новых записей.</summary>
    private async Task<int> CheckOriginalReadContextAsync(CatalogPath path, CatalogPreferences preferences, CancellationToken token)
    {
        var rows = await database.QueryAsync<int>("Catalog.OriginalReadContext", $$"""
            SELECT CASE WHEN (
                SELECT COUNT (*)
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ()) = 1
            AND ({{CatalogSql.MatchesPreferences}}) THEN (
                SELECT TOP (1) КодСотрудника
                FROM Инвентаризация.dbo.Сотрудники
                WHERE SID = SUSER_SID ())
            ELSE 0
            END;
            """, CatalogSql.Parameters(path, preferences), token).ConfigureAwait(false);
        if (rows.Count != 1 || rows[0] <= 0) throw new CatalogAccessException(Guid.NewGuid(), false);
        return rows[0];
    }

    /// <summary>Сопоставляет исходные строки отображения без расширения TOP1001 и требования необязательного бухгалтерского столбца.</summary>
    private static CatalogDocument MapOriginalDocument(OriginalDocumentRow row)
    {
        if (row.КодДокумента <= 0 || row.КодТипаДокумента <= 0 || row.Прочитан is not (0 or 1) || row.КодИзображенияДокументаОсновного is <= 0 ||
            row.ТипДокумента?.Length > 100 || row.НазваниеДокумента?.Length > 100 || row.НомерДокумента?.Length > 50 || row.Описание?.Length > 500 || row.Проведено?.Length > 2)
            throw new InvalidDataException("Invalid original catalog display row.");
        return new(row.КодДокумента, row.КодТипаДокумента, row.ТипДокумента ?? "", row.НазваниеДокумента ?? "", row.НомерДокумента ?? "",
            row.ДатаДокумента, row.Описание ?? "", row.Прочитан == 1, row.КодИзображенияДокументаОсновного, row.Проведено ?? "");
    }

    /// <summary>Сортирует только исходный ограниченный отображаемый набор как клиентская таблица; серверный выбор не меняет.</summary>
    /// <remarks>String comparison follows current client culture; SQL collation is still owned by the procedure predicates.
    /// Nullable dates precede values in ascending order. Stable actual document ID breaks ties before visual pagination.</remarks>
    private static IEnumerable<CatalogDocument> OrderOriginalDocuments(IEnumerable<CatalogDocument> rows, DocumentSort sort)
    {
        IOrderedEnumerable<CatalogDocument>? ordered = null;
        foreach (var term in sort.Terms)
        {
            object? Key(CatalogDocument row) => term.Field switch
            {
                DocumentSortField.DocumentId => row.DocumentId,
                DocumentSortField.Title => row.Title,
                DocumentSortField.TypeName => row.TypeName,
                DocumentSortField.Number => row.Number,
                DocumentSortField.DocumentDate => row.DocumentDate,
                DocumentSortField.IsRead => row.IsRead,
                DocumentSortField.AccountingMarks => row.AccountingMarks,
                DocumentSortField.Description => row.Description,
                _ => null
            };
            ordered = ordered is null ? term.Ascending ? rows.OrderBy(Key) : rows.OrderByDescending(Key)
                : term.Ascending ? ordered.ThenBy(Key) : ordered.ThenByDescending(Key);
        }
        return ordered is null ? rows.OrderBy(x => x.DocumentId) : ordered.ThenBy(x => x.DocumentId);
    }

    /// <summary>Закрытые исходные столбцы; названия и пути не являются диагностическими полями.</summary>
    private sealed class OriginalNodeRow
    {
        public string? Key { get; set; }
        public string? Text { get; set; }
        public int Type { get; set; }
        public int SubNodes { get; set; }
    }

    /// <summary>Точный результат отображения, включая бухгалтерский столбец, который исходная процедура может не вернуть.</summary>
    private sealed class OriginalDocumentRow
    {
        public int КодДокумента { get; set; }
        public int КодТипаДокумента { get; set; }
        public string? ТипДокумента { get; set; }
        public string? НазваниеДокумента { get; set; }
        public string? НомерДокумента { get; set; }
        public DateTime? ДатаДокумента { get; set; }
        public string? Описание { get; set; }
        public int? КодИзображенияДокументаОсновного { get; set; }
        public int Прочитан { get; set; }
        public string? Проведено { get; set; }
    }
}
