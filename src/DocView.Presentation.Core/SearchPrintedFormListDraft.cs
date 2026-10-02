using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Exact-name draft for ТипПечатнойФормыSearchForm; preserves imported tokens and removes positions, not substrings.</summary>
/// <remarks>Used only by an owned criterion editor. DIV-045 preserves whitespace and unrelated/duplicate names.
/// The parent applies the returned patch after session validation; Cancel discards this entire draft.</remarks>
public sealed class SearchPrintedFormListDraft
{
    private readonly string original;
    private readonly bool initialEvery;
    private readonly List<string> items;
    private bool changed;
    /// <summary>Current token snapshot, including invalid imported entries which require explicit review/removal.</summary>
    public IReadOnlyList<string> Items => items.AsReadOnly();
    /// <summary>True requires every name; false preserves the source default OR.</summary>
    public bool Every { get; set; }
    /// <summary>Reads the original value without trimming, deduplication or XML repair.</summary>
    public SearchPrintedFormListDraft(SearchEditorOption option)
    {
        if (option.Name is not ("ПечатнаяФорма" or "ОтсутствуетПечатнаяФорма")) throw new ArgumentException("Expected a printed form condition.");
        original = option.Attributes.GetValueOrDefault("value") ?? "";
        if (original.Length > 110000) throw new ArgumentException("Список печатных форм слишком большой.");
        items = original.Length == 0 ? [] : [.. original.Split(';')];
        if (items.Count > 10000) throw new ArgumentException("Список печатных форм слишком большой.");
        initialEvery = Every = string.Equals(option.Attributes.GetValueOrDefault("mode"), "and", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Appends a fully validated chooser result; malformed new names cannot partially alter the draft.</summary>
    public void Add(IEnumerable<string> names)
    {
        var incoming = names.ToArray();
        if (incoming.Any(n => string.IsNullOrEmpty(n) || n.Contains(';') || n.Length > 4000))
            throw new ArgumentException("Имя формы пусто, слишком длинное или содержит разделитель «;».");
        if (items.Count + incoming.Length > 128) throw new ArgumentException("В условии допускается не более 128 печатных форм.");
        if (string.Join(';', items.Concat(incoming)).Length > 4000) throw new ArgumentException("Список печатных форм превышает 4000 символов.");
        if (incoming.Length == 0) return;
        items.AddRange(incoming); changed = true;
    }
    /// <summary>Removes captured list positions atomically; other occurrences of an identical name remain present.</summary>
    public void Remove(IEnumerable<int> positions)
    {
        var indexes = positions.Distinct().OrderDescending().ToArray();
        if (indexes.Any(i => i < 0 || i >= items.Count)) throw new ArgumentOutOfRangeException(nameof(positions));
        foreach (int index in indexes) items.RemoveAt(index);
        changed |= indexes.Length > 0;
    }
    /// <summary>Returns only user-edited attributes; the original raw value survives a no-op OK.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = changed ? string.Join(';', items) : original };
        if (Every != initialEvery) result["mode"] = Every ? "and" : "or";
        return result;
    }
}
