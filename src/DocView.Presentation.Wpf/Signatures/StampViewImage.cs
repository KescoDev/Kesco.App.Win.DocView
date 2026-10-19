using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>Одна ограниченная замороженная копия пикселей выбранного штампа во владении WPF, независимая от декодирования библиотекой и кэшей страницы.</summary>
internal static class StampViewImage
{
    /// <summary>Заимствует BGRA с непреумноженной прозрачностью; физическая плотность остаётся в переносимой геометрии размещения, а не DPI компоновки WPF.</summary>
    internal static BitmapSource Create(StampBitmap stamp)
    {
        var image = stamp.Image;
        if (image.Width is < 1 or > PageProtocol.MaxDimension || image.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)image.Width * image.Height > PageProtocol.MaxPixels || image.Pixels.LongLength != (long)image.Width * image.Height * 4 ||
            !double.IsFinite(stamp.DpiX) || !double.IsFinite(stamp.DpiY) || stamp.DpiX <= 0 || stamp.DpiY <= 0)
            throw new InvalidDataException("Invalid stamp preview bounds.");
        var result = BitmapSource.Create(image.Width, image.Height, 96, 96, PixelFormats.Bgra32, null, image.Pixels, checked(image.Width * 4));
        result.Freeze(); return result;
    }
}
