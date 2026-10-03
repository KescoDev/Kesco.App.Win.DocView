using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>One retained employee token; an unavailable/invalid code is visible and explicitly removable.</summary>
public sealed class SearchEmployeeDraftRow : INotifyPropertyChanged
{
    private string caption, prefix = "";
    /// <summary>Exact original CSV token; name loading never rewrites it.</summary>
    public string Token { get; }
    /// <summary>Valid positive identity eligible for a bounded name read.</summary>
    public int? Id { get; }
    /// <summary>Display name with the source list's AND/OR prefix where applicable.</summary>
    public string Caption => prefix + caption;
    /// <summary>True after a successful name resolution; absence is not deletion authorization.</summary>
    public bool NameResolved { get; private set; }
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
    internal SearchEmployeeDraftRow(string token)
    {
        Token = token; Id = int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null;
        caption = token.Length == 0 ? "(пустой исходный код)" : $"Код {token}";
    }
    internal void Resolve(string name) { caption = name; NameResolved = true; Changed(); }
    internal void Prefix(string value) { if (prefix == value) return; prefix = value; Changed(); }
    private void Changed() => PropertyChanged?.Invoke(this, new(nameof(Caption)));
}

/// <summary>Detached employee criterion lists; source TemplateList AND/OR and independent From→To values share exact-token ownership.</summary>
/// <remarks>Names resolve only for caller-supplied realized rows. One latest slot bounds lookups; omitted, unavailable
/// and malformed IDs remain visible. Close drains lookup ownership. A new selection is validated completely before
/// publication; Cancel discards the draft, and unchanged lists return the original CSV literally.</remarks>
public sealed class SearchEmployeeListDraft : IAsyncDisposable
{
    private readonly CatalogBrowser browser;
    private readonly LatestOperation names = new();
    private readonly string firstOriginal, secondOriginal;
    private readonly bool initialEvery;
    private bool firstChanged, secondChanged, every;
    /// <summary>First source list, representing senders in a From→To condition.</summary>
    public ObservableCollection<SearchEmployeeDraftRow> First { get; } = [];
    /// <summary>Second source list, representing recipients; absent visually in an ordinary employee list.</summary>
    public ObservableCollection<SearchEmployeeDraftRow> Second { get; } = [];
    /// <summary>Whether this is the source two-list condition without AND/OR controls.</summary>
    public bool TwoLists { get; }
    /// <summary>Source AND/OR state; changing it updates display prefixes without touching raw employee IDs.</summary>
    public bool Every { get => every; set { every = value; Prefixes(); } }
    /// <summary>Safe name-resolution status; it does not affect which employee tokens execute.</summary>
    public string Status { get; private set; } = "";
    /// <summary>Publishes only resolution/status changes; list changes use ObservableCollection notifications.</summary>
    public event EventHandler? Changed;
    /// <summary>Captures both source values without normalizing, deduplicating or loading the directory.</summary>
    public SearchEmployeeListDraft(SearchEditorOption option, CatalogBrowser browser)
    {
        string? editor = SearchSourceCatalog.Find(option.Name)?.LegacyEditor;
        if (editor is not ("EmployeeListSearchForm" or "TwoEmployeesListsSearchForm")) throw new ArgumentException("Expected an employee list criterion.");
        this.browser = browser; TwoLists = editor == "TwoEmployeesListsSearchForm";
        firstOriginal = option.Attributes.GetValueOrDefault("value") ?? "";
        secondOriginal = option.Attributes.GetValueOrDefault("value2") ?? "";
        Read(firstOriginal, First); if (TwoLists) Read(secondOriginal, Second);
        every = initialEvery = string.Equals(option.Attributes.GetValueOrDefault("mode"), "and", StringComparison.OrdinalIgnoreCase); Prefixes();
    }
    private static void Read(string csv, ObservableCollection<SearchEmployeeDraftRow> target)
    {
        if (csv.Length > 110000) throw new ArgumentException("Список сотрудников слишком большой.");
        if (csv.Length == 0) return;
        var tokens = csv.Split(','); if (tokens.Length > 10000) throw new ArgumentException("Список сотрудников слишком большой.");
        foreach (string token in tokens) target.Add(new(token));
    }
    /// <summary>Appends validated chooser results to exactly one list, preserving the source exact-token duplicate rule.</summary>
    public void Add(IEnumerable<LookupEntry> entries, bool second = false)
    {
        var target = List(second); var incoming = entries.ToArray();
        if (incoming.Length > 10000 || incoming.Any(e => e.Id <= 0 || string.IsNullOrEmpty(e.Caption))) throw new ArgumentException("Недопустимый выбор сотрудников.");
        var unique = incoming.GroupBy(e => e.Id).Select(g => g.First()).Where(e => !target.Any(row => row.Token == e.Id.ToString(CultureInfo.InvariantCulture))).ToArray();
        if (target.Count + unique.Length > 10000) throw new ArgumentException("Список сотрудников слишком большой.");
        foreach (var entry in unique) { var row = new SearchEmployeeDraftRow(entry.Id.ToString(CultureInfo.InvariantCulture)); row.Resolve(entry.Caption); target.Add(row); }
        if (unique.Length > 0) { if (second) secondChanged = true; else firstChanged = true; }
        Prefixes();
    }
    /// <summary>Removes the captured row object only, even when another row has the identical ID/token.</summary>
    public void Remove(SearchEmployeeDraftRow row, bool second = false)
    { if (!List(second).Remove(row)) return; if (second) secondChanged = true; else firstChanged = true; Prefixes(); }
    /// <summary>Resolves at most 100 visible identities, leaving missing entries and exact raw tokens intact.</summary>
    public Task ResolveNamesAsync(IEnumerable<SearchEmployeeDraftRow> visible)
    {
        var captured = visible.Where(row => First.Contains(row) || Second.Contains(row)).Distinct().Take(100).ToArray();
        var ids = captured.Where(x => x.Id is > 0).Select(x => x.Id!.Value).Distinct().ToArray();
        return names.RunAsync(ct => browser.SearchEmployeeNamesAsync(ids, ct), result =>
        {
            foreach (var row in captured.Where(row => First.Contains(row) || Second.Contains(row)))
            { var entry = result.FirstOrDefault(x => x.Id == row.Id); if (entry is not null) row.Resolve(entry.Caption); }
            Status = ""; Changed?.Invoke(this, EventArgs.Empty);
        }, _ => { Status = "Имена сотрудников недоступны. Исходные коды сохранены."; Changed?.Invoke(this, EventArgs.Empty); }, _ => { });
    }
    /// <summary>Produces the final detached attributes; only explicit user changes alter raw lists or mode.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = firstChanged ? string.Join(',', First.Select(x => x.Token)) : firstOriginal };
        if (TwoLists) result["value2"] = secondChanged ? string.Join(',', Second.Select(x => x.Token)) : secondOriginal;
        else if (Every != initialEvery) result["mode"] = Every ? "and" : "or";
        return result;
    }
    private ObservableCollection<SearchEmployeeDraftRow> List(bool second) => second && !TwoLists ? throw new InvalidOperationException("No second employee list.") : second ? Second : First;
    private void Prefixes() { for (int i = 0; i < First.Count; i++) First[i].Prefix(!TwoLists && i > 0 ? Every ? "и " : "или " : ""); }
    /// <inheritdoc />
    public ValueTask DisposeAsync() => names.DisposeAsync();
}
