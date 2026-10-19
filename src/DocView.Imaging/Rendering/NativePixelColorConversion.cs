using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Shared deterministic sample luminance for TIFF/PDF output and pre-resampling editor previews.</summary>
/// <remarks>DIV-091 replaces differing legacy GDI display/serialization paths. This is an explicit luma
/// conversion, not ICC colour management or alpha compositing. Preserve/Color never call this helper.</remarks>
internal static class NativePixelColorConversion
{
    internal static bool IsMonochrome(NativePixelColor color) => color is NativePixelColor.Grayscale or NativePixelColor.BlackWhite;

    /// <summary>White remains 255; thresholding follows integer luminance without float rounding or dithering.</summary>
    internal static byte Convert(byte red, byte green, byte blue, NativePixelColor color)
    {
        int gray = (30 * red + 59 * green + 11 * blue) / 100;
        return color switch
        {
            NativePixelColor.Grayscale => (byte)gray,
            NativePixelColor.BlackWhite => gray >= 128 ? byte.MaxValue : (byte)0,
            _ => throw new ArgumentException("No monochrome conversion requested.")
        };
    }
}
