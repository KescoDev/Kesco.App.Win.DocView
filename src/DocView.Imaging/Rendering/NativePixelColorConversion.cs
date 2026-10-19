using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общая однозначная яркость отсчётов для вывода TIFF/PDF и просмотра редактора до изменения размера.</summary>
/// <remarks>DIV-091 replaces differing legacy GDI display/serialization paths. This is an explicit luma
/// conversion, not ICC colour management or alpha compositing. Preserve/Color never call this helper.</remarks>
internal static class NativePixelColorConversion
{
    internal static bool IsMonochrome(NativePixelColor color) => color is NativePixelColor.Grayscale or NativePixelColor.BlackWhite;

    /// <summary>Белый остаётся 255; порог применяется после целочисленной яркости без округления float и рассеивания ошибки.</summary>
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
