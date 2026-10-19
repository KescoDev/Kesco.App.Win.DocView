using DocView.Domain;

namespace DocView.Persistence.SqlServer;

/// <summary>Разрешённый набор сортировок SQL 2008 R2 уже разрешённого представления документов CTE.</summary>
/// <remarks>Used only before ROW_NUMBER in providers. Aliases are fixed provider-owned strings;
/// no profile values are interpolated. Existing database collation and NULL ordering are retained.</remarks>
internal static class DocumentOrderSql
{
    /// <summary>Создаёт приоритетный порядок с постоянным разрешением равенства по идентификатору; Default сохраняет исходную сортировку.</summary>
    internal static string For(DocumentSort sort, string defaultOrder, bool work = false)
    {
        if (sort.Terms.Count == 0) return defaultOrder;
        var expressions = sort.Terms.Where(term => work || term.Field != DocumentSortField.MessageAt)
            .Select(term => Column(term.Field, work) + (term.Ascending ? " ASC" : " DESC")).ToList();
        if (work) expressions.Add("WorkItemId DESC");
        else if (sort.Terms.All(x => x.Field != DocumentSortField.DocumentId)) expressions.Add("DocumentId ASC");
        return string.Join(",", expressions);
    }
    private static string Column(DocumentSortField field, bool work) => field switch
    {
        DocumentSortField.DocumentId => "DocumentId", DocumentSortField.Title => "Title",
        DocumentSortField.TypeName => "TypeName", DocumentSortField.Number => "Number",
        DocumentSortField.DocumentDate => "DocumentDate", DocumentSortField.MessageAt => work ? "MessageAt" : "DocumentId",
        DocumentSortField.IsRead => "IsRead", DocumentSortField.AccountingMarks => "AccountingMarks",
        DocumentSortField.Description => "Description", _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
}
