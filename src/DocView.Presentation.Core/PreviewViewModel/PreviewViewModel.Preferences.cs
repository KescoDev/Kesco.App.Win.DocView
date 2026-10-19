namespace DocView.Presentation.Core;

public sealed partial class PreviewViewModel
{
    /// <summary>Применяет начальную локальную видимость этого представления без выполнения команды, выбора или декодирования.</summary>
    /// <remarks>Existing image-context gate still suppresses thumbnails for documents without images.</remarks>
    public void ApplyThumbnailPreference(bool visible) => ThumbnailsVisible = visible;
}
