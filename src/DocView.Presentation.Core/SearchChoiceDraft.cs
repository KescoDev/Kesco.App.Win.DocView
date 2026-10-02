using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>One source checkbox caption and bit value; no UI control or provider dependency.</summary>
public sealed record SearchBitChoice(int Bit, string Caption);

/// <summary>Detached TIFF/PDF or distribution-method selection for the source vertical checkbox dialogs.</summary>
/// <remarks>Retains the original value on a no-op, including malformed imported values for later explicit review.
/// A format edit chooses a valid nonempty TIF/PDF set. Transport edits change only the selected known bit,
/// preserving unknown imported bits instead of silently repairing them. Cancel discards this state.</remarks>
public sealed class SearchChoiceDraft
{
    private readonly string original;
    private int value;
    private bool changed;
    /// <summary>Image format has an at-least-one constraint; distribution methods allow an empty selection.</summary>
    public bool IsFormat { get; }
    /// <summary>Source order/captions, materialized once for a small owned dialog.</summary>
    public IReadOnlyList<SearchBitChoice> Choices { get; }
    /// <summary>Captures source bit flags without changing XML or performing a search.</summary>
    public SearchChoiceDraft(SearchEditorOption option)
    {
        string? editor = SearchSourceCatalog.Find(option.Name)?.LegacyEditor;
        if (editor is not ("ТипФайлаИзображенияSearchForm" or "SpreadOutHowSearchForm")) throw new ArgumentException("Unknown source checkbox editor.");
        IsFormat = editor == "ТипФайлаИзображенияSearchForm"; original = option.Attributes.GetValueOrDefault("value") ?? "";
        int.TryParse(original, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        Choices = Array.AsReadOnly(IsFormat ? new SearchBitChoice[] { new(1, "TIFF"), new(2, "PDF") } :
            [new(1, "отправлено по электронной почте"), new(2, "сохранено на диск"), new(4, "распечатано на принтере"), new(8, "отправлено по факсу")]);
    }
    /// <summary>Current visible checkbox state; no display operation marks the draft changed.</summary>
    public bool Selected(int bit) => (value & bit) == bit;
    /// <summary>Applies an explicit known checkbox edit; unchecking the last format checks the other one, as in source.</summary>
    public void Set(int bit, bool selected)
    {
        if (Choices.All(x => x.Bit != bit)) throw new ArgumentOutOfRangeException(nameof(bit));
        int next = selected ? value | bit : value & ~bit;
        if (IsFormat) { next &= 3; if (next == 0) next = bit == 1 ? 2 : 1; }
        if (next == value) return;
        value = next; changed = true;
    }
    /// <summary>Serializes only an explicit edit; unsupported original text stays visible to the search analyzer.</summary>
    public string Value => changed ? value.ToString(CultureInfo.InvariantCulture) : original;
}
