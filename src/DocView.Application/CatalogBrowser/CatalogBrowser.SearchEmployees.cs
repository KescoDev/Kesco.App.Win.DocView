using DocView.Domain;

namespace DocView.Application;

/// <summary>Historical employee criteria reads, isolated from B06 send eligibility and external HTML selection.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Reads one bounded name-expression page; the caller retains the original input separately.</summary>
    public Task<LookupPage> SearchEmployeesAsync(string text, PageRequest page, CancellationToken token) => Run("Catalog.SearchEmployees", async ct =>
    {
        var expression = new EmployeeSearch(text, preserveLiterals: true);
        var result = await SearchEmployees.ReadSearchEmployeesAsync(expression, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Resolves only captured viewport IDs under a single read deadline; unknown IDs remain in the caller's draft.</summary>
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
