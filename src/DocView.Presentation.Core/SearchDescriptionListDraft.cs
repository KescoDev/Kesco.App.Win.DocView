using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Detached TextListSearchForm list with source Add/replace, Delete and AND/OR semantics.</summary>
/// <remarks>DIV-011 preserves whitespace/punctuation instead of the source Trim/comma-to-space/regex rewriting.
/// Commas remain the existing list delimiter and are displayed as separate entries. Imported empty/invalid
/// entries remain visible until explicitly removed or reviewed. Pending edits affect an existing list only
/// through Add; as in source, OK uses pending text directly only when the list is empty.</remarks>
public sealed class SearchDescriptionListDraft
{
    private readonly string original;
    private readonly bool originalEvery;
    private readonly List<string> items;
    private bool changed;
    /// <summary>Read-only token snapshot; no invalid imported token is hidden by this model.</summary>
    public IReadOnlyList<string> Items => items.AsReadOnly();
    /// <summary>Selected original list position, or -1 for a new entry.</summary>
    public int SelectedIndex { get; private set; } = -1;
    /// <summary>Detached text box, including meaningful whitespace.</summary>
    public string Pending { get; set; } = "";
    /// <summary>True is AND, false is the legacy OR default.</summary>
    public bool Every { get; set; }
    /// <summary>Captures the description's original comma list without compatibility rewriting.</summary>
    public SearchDescriptionListDraft(SearchEditorOption option)
    {
        if (option.Name != "Описание") throw new ArgumentException("Expected the document description condition.");
        original = option.Attributes.GetValueOrDefault("value") ?? "";
        if (original.Length > 110000) throw new ArgumentException("Список текста слишком большой.");
        items = original.Length == 0 ? [] : [.. original.Split(',')];
        if (items.Count > 10000) throw new ArgumentException("Список текста слишком большой.");
        originalEvery = Every = string.Equals(option.Attributes.GetValueOrDefault("mode"), "and", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Copies the selected term to the source input field; selection itself never edits the list.</summary>
    public void Select(int index)
    {
        if (index < -1 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        SelectedIndex = index; Pending = index < 0 ? "" : items[index];
    }
    /// <summary>Builds a complete candidate before publishing an explicit replacement/addition; duplicates are exact string identities.</summary>
    public void AddOrReplace()
    {
        if (Pending.Length == 0) throw new ArgumentException("Введите текст.");
        if (SelectedIndex >= 0 && items[SelectedIndex] == Pending) return;
        var incoming = Pending.Split(',');
        if (incoming.Any(x => x.Length == 0)) throw new ArgumentException("Между запятыми должен быть текст.");
        var next = items.ToList(); if (SelectedIndex >= 0) next.RemoveAt(SelectedIndex);
        foreach (var value in incoming) if (!next.Contains(value, StringComparer.Ordinal)) next.Add(value);
        if (next.Count > 128 || string.Join(',', next).Length > 4000) throw new ArgumentException("Не более 128 фрагментов и 4000 символов.");
        if (!next.SequenceEqual(items, StringComparer.Ordinal)) { items.Clear(); items.AddRange(next); changed = true; }
        SelectedIndex = -1; Pending = "";
    }
    /// <summary>Deletes one selected position, including a malformed imported token, only on explicit user action.</summary>
    public void Remove()
    {
        if (SelectedIndex < 0) return;
        items.RemoveAt(SelectedIndex); SelectedIndex = -1; Pending = ""; changed = true;
    }
    /// <summary>Returns exact list text on a no-op and patches the mode only when its radio selection changed.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        string value = items.Count == 0 ? Pending : changed ? string.Join(',', items) : original;
        var patch = new Dictionary<string, string> { ["value"] = value };
        if (Every != originalEvery) patch["mode"] = Every ? "and" : "or";
        return patch;
    }
}
