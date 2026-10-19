namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Applies this view's initial local visibility without executing a command, selection or decode.</summary>
    /// <remarks>Existing image-context gate still suppresses thumbnails for documents without images.</remarks>
    public void ApplyThumbnailPreference(bool visible) => ThumbnailsVisible = visible;
}
