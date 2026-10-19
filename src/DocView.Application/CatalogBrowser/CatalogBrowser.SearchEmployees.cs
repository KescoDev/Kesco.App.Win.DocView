using DocView.Domain;

namespace DocView.Application;

/// <summary>Читает исторические критерии сотрудников отдельно от проверки возможности отправки и внешнего выбора через HTML.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Читает одну ограниченную страницу по выражению имени; вызывающая сторона отдельно сохраняет исходный ввод.</summary>
    public Task<LookupPage> SearchEmployeesAsync(string text, PageRequest page, CancellationToken token) => Run("Catalog.SearchEmployees", async ct =>
    {
        var expression = new EmployeeSearch(text, preserveLiterals: true);
        var result = await SearchEmployees.ReadSearchEmployeesAsync(expression, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Разрешает только зафиксированные видимые идентификаторы в пределах одного срока чтения; неизвестные остаются в черновике вызывающей стороны.</summary>
    public Task<IReadOnlyList<LookupEntry>> SearchEmployeeNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Run("Catalog.SearchEmployeeNames", async ct =>
    {
        var captured = ids.ToArray();
        if (captured.Length > 100 || captured.Any(x => x <= 0) || captured.Distinct().Count() != captured.Length) throw new ArgumentException("Invalid employee ID page.");
        if (captured.Length == 0) return Array.Empty<LookupEntry>();
        var result = await SearchEmployees.ReadSearchEmployeeNamesAsync(captured, ct).ConfigureAwait(false);
        ValidateTypeNames(result, captured.Length);
        if (result.Any(x => !captured.Contains(x.Id))) throw new InvalidDataException("Unexpected employee identity.");
        return result;
    }, token);
    private ISearchEmployeeReader SearchEmployees => lookups as ISearchEmployeeReader ?? throw new NotSupportedException("Historical employee directory unavailable.");
}
