using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Whole-fixture ordering before Skip/Take, without simulating SQL collation or materializing visual rows.</summary>
internal static class SimulatedDocumentOrder
{
    /// <summary>Orders Work using the same displayed values and WorkItem identity as the SQL projection.</summary>
    internal static IEnumerable<WorkDocument> Work(IEnumerable<WorkDocument> rows, DocumentSort sort) =>
        sort.Terms.Count == 0 ? rows : Apply(rows, sort, (row, field) => Value(field, row.DocumentId, row.Title, row.TypeName,
            row.Number, row.DocumentDate, row.MessageAt, row.IsRead, row.AccountingMarks, row.Description)).ThenByDescending(x => x.WorkItemId);
    /// <summary>Orders authorized catalog rows before the bounded page is taken.</summary>
    internal static IEnumerable<CatalogDocument> Catalog(IEnumerable<CatalogDocument> rows, DocumentSort sort) =>
        sort.Terms.Count == 0 ? rows.OrderBy(x => x.DocumentId) : Apply(rows, sort, (row, field) => Value(field, row.DocumentId,
            row.Title, row.TypeName, row.Number, row.DocumentDate, null, row.IsRead, row.AccountingMarks, row.Description)).ThenBy(x => x.DocumentId);
    /// <summary>Orders current Found/direct-query rows, retaining the existing source default.</summary>
    internal static IEnumerable<FoundDocument> Found(IEnumerable<FoundDocument> rows, DocumentSort sort) =>
        sort.Terms.Count == 0 ? rows.OrderByDescending(x => x.DocumentDate).ThenByDescending(x => x.DocumentId) :
        Apply(rows, sort, (row, field) => Value(field, row.DocumentId, row.Title, row.TypeName, row.Number,
            row.DocumentDate, null, row.IsRead, row.AccountingMarks, row.Description)).ThenBy(x => x.DocumentId);
    private static IOrderedEnumerable<T> Apply<T>(IEnumerable<T> rows, DocumentSort sort, Func<T, DocumentSortField, object?> value)
    {
        IOrderedEnumerable<T>? ordered = null;
        foreach (var term in sort.Terms)
        {
            Func<T, object?> key = row => value(row, term.Field);
            ordered = ordered is null ? term.Ascending ? rows.OrderBy(key, Values) : rows.OrderByDescending(key, Values) :
                term.Ascending ? ordered.ThenBy(key, Values) : ordered.ThenByDescending(key, Values);
        }
        return ordered!;
    }
    private static object? Value(DocumentSortField field, int id, string title, string type, string number, DateTime? date,
        DateTime? message, bool read, string accounting, string description) => field switch
    {
        DocumentSortField.DocumentId => id, DocumentSortField.Title => title, DocumentSortField.TypeName => type,
        DocumentSortField.Number => number, DocumentSortField.DocumentDate => date, DocumentSortField.MessageAt => message,
        DocumentSortField.IsRead => read, DocumentSortField.AccountingMarks => accounting, DocumentSortField.Description => description,
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
    private static readonly IComparer<object?> Values = Comparer<object?>.Create((left, right) =>
        left is string text && right is string other ? StringComparer.OrdinalIgnoreCase.Compare(text, other) :
        left is null ? right is null ? 0 : -1 : right is null ? 1 : ((IComparable)left).CompareTo(right));
}
