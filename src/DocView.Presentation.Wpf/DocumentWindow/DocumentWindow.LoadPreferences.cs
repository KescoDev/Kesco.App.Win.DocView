using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private PreviewLoadPreferenceBinding? loadPreferences;
    internal void AttachLoadPreferences(WorkspaceDisplayViewModel owner)
    {
        if (closing || loadPreferences is not null) return;
        loadPreferences = new(controller.Preview, owner, false, () => !closing); loadPreferences.Initialize();
        surface.AttachLoadPreferences(owner, false);
    }
    internal void DetachLoadPreferences()
    { loadPreferences?.Dispose(); loadPreferences = null; surface.DetachLoadPreferences(); }
}
