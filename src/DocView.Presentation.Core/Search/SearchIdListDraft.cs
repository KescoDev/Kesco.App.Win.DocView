using System.Globalization;

namespace DocView.Presentation.Core;

/// <summary>Detached source document-ID editor list, preserving imported tokens instead of silently filtering them.</summary>
/// <remarks>Source КодДокументаSearchForm supplies Add/Delete/single-row selection and prepends pending text on OK.
/// DIV-041 retains ten-digit Int32 identities and malformed imported tokens for explicit correction/review.
/// This model never executes a search, parses XML, grants access or drops a condition.</remarks>
public sealed class SearchIdListDraft
{
    private readonly string original;
    private readonly List<string> items;
    private bool changed;
    /// <summary>Current display snapshot; tokens may be invalid and must not be hidden by the View.</summary>
    public IReadOnlyList<string> Items => items.AsReadOnly();
    /// <summary>Uncommitted input box; Cancel discards it along with this whole draft.</summary>
    public string Pending { get; set; } = "";
    /// <summary>Copies bounded CSV without rewriting whitespace, duplicates, empty or malformed imported tokens.</summary>
    public SearchIdListDraft(string value)
    {
        if (value.Length > 110000) throw new ArgumentException("Слишком большой список кодов.");
        original = value; items = value.Length == 0 ? [] : [.. value.Split(',')];
        if (items.Count > 10000) throw new ArgumentException("Не более 10000 кодов документов.");
    }
    /// <summary>Adds a new valid exact identity once; duplicate Add keeps pending text as the source did.</summary>
    public void Add()
    {
        string id = ValidPending();
        if (items.Contains(id, StringComparer.Ordinal)) return;
        if (items.Count >= 10000) throw new ArgumentException("Не более 10000 кодов документов.");
        items.Add(id); Pending = ""; changed = true;
    }
    /// <summary>Deletes the selected token only; invalid imported tokens also require this explicit action.</summary>
    public void Remove(int index)
    {
        if (index < 0 || index >= items.Count) throw new ArgumentOutOfRangeException(nameof(index));
        items.RemoveAt(index); changed = true;
    }
    /// <summary>Returns the exact original CSV on a no-op, otherwise the source pending-first list without silent invalid-token cleanup.</summary>
    public string Value()
    {
        if (string.IsNullOrWhiteSpace(Pending))
        {
            if (items.Count == 0) throw new ArgumentException("Укажите код документа.");
            return changed ? string.Join(',', items) : original;
        }
        string id = ValidPending();
        if (!changed && items.Count > 0 && items[0] == id && items.Count(x => x == id) == 1) return original;
        var result = new[] { id }.Concat(items.Where(x => x != id)).ToArray();
        if (result.Length > 10000) throw new ArgumentException("Не более 10000 кодов документов.");
        return string.Join(',', result);
    }
    private string ValidPending()
    {
        string value = Pending.Replace(".", "", StringComparison.Ordinal).Trim();
        if (value.Length is < 1 or > 10 || value[0] is < '1' or > '9' || value.Any(x => x is < '0' or > '9') ||
            !int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int id) || id <= 0)
            throw new ArgumentException("Укажите положительный код документа в диапазоне Int32.");
        return value;
    }
}
