using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class CatalogViewModel
{
    /// <summary>Only future link popups capture this default; an existing popup owns its detached settings.</summary>
    public DocumentLinkViewPreferences LinkDisplayPreferences { get; private set; } = new();
    /// <summary>Accepts local B19 display defaults without navigation, reads, writes or cancellation.</summary>
    public void ConfigureLinkDisplayPreferences(DocumentLinkDisplayPreference preferences)
    {
        if (closed) return;
        preferences.Validate();
        LinkDisplayPreferences = new(preferences.TypeGroupingThreshold, preferences.Sort);
    }
}
