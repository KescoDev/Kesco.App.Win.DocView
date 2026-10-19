using DocView.Domain;

namespace DocView.Application;

/// <summary>Интерфейсы операций PersonBlock с ограниченным чтением и отдельным явно наблюдаемым изменением списка недавнего использования.</summary>
public sealed partial class CatalogBrowser
{
    /// <summary>Загружает предлагаемые недавно использованные лица; пустой ввод не приводит к полному перебору справочника.</summary>
    public Task<LookupPage> RecentPersonsAsync(string text, PageRequest page, CancellationToken token) => Run("Catalog.RecentPersons", async ct =>
    {
        var search = new RecentPersonSearch(text);
        if (search.Words.Count == 0) return new LookupPage([], false);
        var result = await SearchPersons.ReadRecentPersonsAsync(search, page, ct).ConfigureAwait(false);
        ValidateTypeNames(result.Items, page.Size); return result;
    }, token);
    /// <summary>Разрешает только зафиксированные видимые идентификаторы; пропуски сохраняются как исходные элементы вызывающей стороны.</summary>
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
    /// <summary>Запоминает один осознанный выбор по исходным правилам запуска; отмена и неопределённость фиксации передаются без повторных попыток.</summary>
    public Task<bool> RememberSearchPersonAsync(int id, CancellationToken token) => Run("Catalog.RememberSearchPerson", ct =>
    { ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id); return SearchPersons.RememberSearchPersonAsync(id, ct); }, token);
    private ISearchPersonDirectory SearchPersons => lookups as ISearchPersonDirectory ?? throw new NotSupportedException("Person search directory unavailable.");
}
