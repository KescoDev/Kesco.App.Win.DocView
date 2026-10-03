using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

public sealed partial class ProcessEditingArtifactProvider
{
    /// <summary>Maps captured Domain conversion intent explicitly for both private output and preview; undefined values cannot become Preserve.</summary>
    private static NativePixelColor NativeColor(EditingColorMode color) => color switch
    {
        EditingColorMode.Preserve => NativePixelColor.Preserve,
        EditingColorMode.Color => NativePixelColor.Color,
        EditingColorMode.Grayscale => NativePixelColor.Grayscale,
        EditingColorMode.BlackWhite => NativePixelColor.BlackWhite,
        _ => throw new ArgumentException("Invalid editing colour mode.")
    };
}
