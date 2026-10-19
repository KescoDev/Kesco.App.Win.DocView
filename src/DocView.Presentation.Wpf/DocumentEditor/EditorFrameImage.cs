using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>Копирует заимствованное ограниченное представление BGRA в замороженное изображение отображения WPF.</summary>
/// <remarks>Called only for a changed current frame or a realized thumbnail. No source decoding or
/// full-page cache lives here. The caller releases this copy on revision/authority/viewport invalidation.</remarks>
internal static class EditorFrameImage
{
    internal static BitmapSource Create(PageFrame frame)
    {
        if (frame.Width is < 1 or > PageProtocol.MaxDimension || frame.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)frame.Width * frame.Height > PageProtocol.MaxPixels || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
            throw new InvalidDataException("Invalid editor rendition bounds.");
        var image = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, checked(frame.Width * 4));
        image.Freeze(); return AnnulledPageImage.Apply(frame, image);
    }
}
