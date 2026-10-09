using System.ComponentModel;
using DocView.Presentation.Core;

namespace DocView.Presentation.Wpf;

internal sealed partial class MainWindow
{
    private ThumbnailPreferenceBinding? thumbnailPreferences;
    internal void AttachThumbnailPreferences()
    {
        if (thumbnailPreferences is not null || model.Preview is not { } preview) return;
        thumbnailPreferences = new(preview, display, () => !closing);
        workspace.PropertyChanged += InitializeThumbnailPreferences;
        InitializeThumbnailPreferences(this, new(null));
    }
    private void InitializeThumbnailPreferences(object? sender, PropertyChangedEventArgs args)
    {
        if (!displayReady || closing) return;
        thumbnailPreferences?.Initialize();
        workspace.PropertyChanged -= InitializeThumbnailPreferences;
    }
    internal void DetachThumbnailPreferences()
    {
        workspace.PropertyChanged -= InitializeThumbnailPreferences;
        thumbnailPreferences?.Dispose(); thumbnailPreferences = null;
    }
}
