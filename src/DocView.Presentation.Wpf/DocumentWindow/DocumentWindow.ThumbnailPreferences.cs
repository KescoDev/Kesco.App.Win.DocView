using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class DocumentWindow
{
    private ThumbnailPreferenceBinding? thumbnailPreferences;
    internal void AttachThumbnailPreferences(WorkspaceDisplayViewModel owner)
    {
        if (closing || thumbnailPreferences is not null) return;
        thumbnailPreferences = new(controller.Preview, owner, () => !closing);
        thumbnailPreferences.Initialize();
    }
    internal void DetachThumbnailPreferences() { thumbnailPreferences?.Dispose(); thumbnailPreferences = null; }
}
