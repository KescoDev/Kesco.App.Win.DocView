using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Сортировка всего тестового набора до Skip/Take без имитации правил сравнения SQL и создания визуальных строк.</summary>
internal static class SimulatedDocumentOrder
{
    /// <summary>Сортирует Work по тем же отображаемым значениям и идентификатору WorkItem, что представление SQL.</summary>
    internal static IEnumerable<WorkDocument> Work(IEnumerable<WorkDocument> rows, DocumentSort sort) =>
        sort.Terms.Count == 0 ? rows : Apply(rows, sort, (row, field) => Value(field, row.DocumentId, row.Title, row.TypeName,
            row.Number, row.DocumentDate, row.MessageAt, row.IsRead, row.AccountingMarks, row.Description)).ThenByDescending(x => x.WorkItemId);
    /// <summary>Сортирует разрешённые строки каталога до выбора ограниченной страницы.</summary>
    internal static IEnumerable<CatalogDocument> Catalog(IEnumerable<CatalogDocument> rows, DocumentSort sort) =>
        sort.Terms.Count == 0 ? rows.OrderBy(x => x.DocumentId) : Apply(rows, sort, (row, field) => Value(field, row.DocumentId,
            row.Title, row.TypeName, row.Number, row.DocumentDate, null, row.IsRead, row.AccountingMarks, row.Description)).ThenBy(x => x.DocumentId);
    /// <summary>Сортирует текущие строки Found и прямого запроса с сохранением существующего исходного порядка по умолчанию.</summary>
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
