using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>One bounded frozen WPF-owned copy of selected stamp pixels, independent of native decode and page caches.</summary>
internal static class StampViewImage
{
    /// <summary>Borrows straight-alpha BGRA; source physical density stays in the portable placement geometry, not WPF layout DPI.</summary>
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
