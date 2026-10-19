using System.ComponentModel;
using System.Globalization;
using DocView.Application;

namespace DocView.Presentation.Core;

/// <summary>Detached local link draft; defaults, edits and cancellation never write a store.</summary>
public sealed class DocumentLinkSettingsDraft : INotifyPropertyChanged
{
    private readonly CultureInfo culture;
    private int sort, mode;
    private string threshold;
    /// <summary>Captures numeric culture once so a later UI language change cannot reinterpret pending input.</summary>
    public DocumentLinkSettingsDraft(DocumentLinkDisplayPreference value, CultureInfo culture)
    {
        value.Validate(); this.culture = CultureInfo.ReadOnly((CultureInfo)culture.Clone());
        sort = value.Sort; mode = value.Mode; threshold = value.TypeGroupingThreshold.ToString(this.culture);
    }
    /// <summary>Imported source type ordering is preserved but has no invented live sorting action.</summary>
    public int Mode => mode;
    /// <summary>Source document sorting index0/1/2, independent of localized captions.</summary>
    public int Sort { get => sort; set { if (sort == value) return; sort = value; Changed(); } }
    /// <summary>Nonnegative count, parsed only in the captured input culture.</summary>
    public string Threshold { get => threshold; set { if (threshold == value) return; threshold = value; Changed(); } }
    /// <summary>Resets this draft alone to source values.</summary>
    public void Defaults() { sort = 2; mode = 1; threshold = 15.ToString(culture); Changed(); }
    /// <summary>Builds only a validated snapshot; caller explicitly applies it to its existing profile owner.</summary>
    public bool TryBuild(out DocumentLinkDisplayPreference? value)
    {
        value = null;
        if (sort is < 0 or > 2 || threshold is null || threshold.Length > 12 ||
            !int.TryParse(threshold, NumberStyles.Integer, culture, out int count) || count < 0) return false;
        value = new(mode, sort, count); return true;
    }
    private void Changed() => PropertyChanged?.Invoke(this, new(null));
    /// <inheritdoc />
    public event PropertyChangedEventHandler? PropertyChanged;
}
