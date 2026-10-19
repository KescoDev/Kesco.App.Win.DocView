using DocView.Application;
using DocView.Domain;

namespace DocView.Simulation;

/// <summary>Одна явная искусственная связь формы и типа; названия являются точными поисковыми значениями, а не локализованными псевдонимами.</summary>
public sealed record SimulatedPrintableForm(int Id, int TypeId, string Caption);

/// <summary>Справочник печатных форм только стенда; скопированные сведения подключения заменяют vwПечатныеФормы без заявления об имитации его прав.</summary>
public sealed partial class SimulatedCatalogStore : IPrintedFormLookupReader
{
    private IReadOnlyList<SimulatedPrintableForm> printedForms = [];
    /// <summary>Тестовые сведения при сборке зависимостей, скопированные против изменения набора вызывающей стороны во время чтения.</summary>
    public IReadOnlyList<SimulatedPrintableForm> PrintedForms
    { get => printedForms; init => printedForms = Array.AsReadOnly(value.ToArray()); }
    /// <inheritdoc />
    public Task<LookupPage> ReadPrintableTypesAsync(string text, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(PrintPage(types.Where(t => printedForms.Any(f => f.TypeId == t.Id))
            .Select(t => new LookupEntry(t.Id, t.Caption)), text, page));
    }
    /// <inheritdoc />
    public Task<LookupPage> ReadPrintedFormsAsync(int? typeId, string text, PageRequest page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        return Task.FromResult(PrintPage(printedForms.Where(f => (typeId is null || f.TypeId == typeId) && f.Id > 0 && f.Caption.Length > 0)
            .GroupBy(f => f.Caption, StringComparer.Ordinal).Select(g => new LookupEntry(g.Min(f => f.Id), g.Key)), text, page));
    }
    private static LookupPage PrintPage(IEnumerable<LookupEntry> entries, string text, PageRequest page)
    {
        var rows = entries.Where(e => e.Caption.Length > 0 && e.Caption.Contains(text, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.Caption, StringComparer.Ordinal).ThenBy(e => e.Id).Skip(page.Offset).Take(page.Size + 1).ToArray();
        return new(rows.Take(page.Size).ToArray(), rows.Length > page.Size);
    }
}
