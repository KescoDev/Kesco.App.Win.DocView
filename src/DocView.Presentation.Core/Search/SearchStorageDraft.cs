using System.Globalization;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Detached storage condition preserving imported value/subnodes until explicitly changed.</summary>
/// <remarks>Source Хранилище constructor makes subnode selection available for both positive and negative criteria.
/// Lookup failure cannot replace the original ID with zero. SelectArchiveDialog returns authoritative HasChildren.</remarks>
public sealed class SearchStorageDraft
{
    private readonly string original;
    private readonly bool originalSubnodes;
    private StorageDirectoryEntry? chosen;
    /// <summary>Positive Int32 usable for optional name/path resolution; invalid raw input remains in the draft.</summary>
    public int? Id => chosen?.Id ?? (int.TryParse(original, NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && id > 0 ? id : null);
    /// <summary>Visible fallback preserves unavailable identity rather than displaying an invented directory caption.</summary>
    public string Caption => chosen?.Caption ?? (original.Length == 0 || original == "0" ? "Не выбрано" : $"Код {original}");
    /// <summary>Include nested storages; choosing a parent/leaf sets this from directory facts, not materialized UI children.</summary>
    public bool Subnodes { get; set; }
    /// <summary>Copies source input without rewriting it on open.</summary>
    public SearchStorageDraft(SearchEditorOption option)
    {
        if (option.Name is not ("Image.Хранилище" or "Image.НеВХранилище")) throw new ArgumentException("Expected a storage condition.");
        original = option.Attributes.GetValueOrDefault("value") ?? "";
        originalSubnodes = Subnodes = string.Equals(option.Attributes.GetValueOrDefault("subnodes"), "true", StringComparison.OrdinalIgnoreCase);
    }
    /// <summary>Accepts the explicit chooser result; this never authorizes operations on documents in that storage.</summary>
    public void Choose(StorageDirectoryEntry entry)
    {
        if (entry.Id <= 0 || string.IsNullOrEmpty(entry.Caption)) throw new ArgumentException("Invalid storage choice.");
        chosen = entry; Subnodes = entry.HasChildren;
    }
    /// <summary>Returns an exact untouched value or the explicitly chosen ID plus changed descendant flag.</summary>
    public IReadOnlyDictionary<string, string> Attributes()
    {
        var result = new Dictionary<string, string> { ["value"] = chosen is null ? original : chosen.Id.ToString(CultureInfo.InvariantCulture) };
        if (Subnodes != originalSubnodes) result["subnodes"] = Subnodes ? "true" : "false";
        return result;
    }
}
