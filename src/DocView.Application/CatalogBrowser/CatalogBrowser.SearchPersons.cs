using DocView.Domain;

namespace DocView.Application;

/// <summary>PersonBlock workflow ports with bounded reads and an explicit separately observable recent-use mutation.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Loads source recent-person suggestions; empty input does not become a full-directory scan.</summary>
    public Task<LookupPage> RecentPersonsAsync(string text, PageRequest page, CancellationToken token) => Run("Catalog.RecentPersons", async ct =>
    {
        var search = new RecentPersonSearch(text);
        if (search.Words.Count == 0) return new LookupPage([], false);
        var result = await SearchPersons.ReadRecentPersonsAsync(search, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Resolves only captured visible IDs; omitted entries remain the original caller-owned tokens.</summary>
    public Task<IReadOnlyList<LookupEntry>> SearchPersonNamesAsync(IReadOnlyList<int> ids, CancellationToken token) => Run("Catalog.SearchPersonNames", async ct =>
    {
        var captured = ids.ToArray();
        if (captured.Length > 100 || captured.Any(x => x <= 0) || captured.Distinct().Count() != captured.Length) throw new ArgumentException("Invalid person ID page.");
        if (captured.Length == 0) return Array.Empty<LookupEntry>();
        var result = await SearchPersons.ReadSearchPersonNamesAsync(captured, ct).ConfigureAwait(false);
        ValidateTypeNames(result, captured.Length);
        if (result.Any(x => !captured.Contains(x.Id))) throw new InvalidDataException("Unexpected person identity.");
        return result;
    }, token);
    /// <summary>Remembers one deliberate choice using original trigger semantics; cancellation/commit uncertainty propagates without retries.</summary>
    public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token) => Run("Catalog.RememberSearchPerson", ct =>
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); return SearchPersons.RememberSearchPersonAsync(id, ct); }, token);
    private ISearchPersonDirectory SearchPersons => lookups as ISearchPersonDirectory ?? throw new NotSupportedException("Person search directory unavailable.");
}
