using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>Ограниченное отображение уже отрисованного PageFrame как BGRA только средствами WPF без декодирования и ввода-вывода.</summary>
internal static class FeaturePreviewImage
{
    internal static BitmapSource Create(PageFrame frame)
    {
        FeaturePreviewRules.Validate(frame);
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, checked(frame.Width * 4));
        bitmap.Freeze(); return bitmap;
    }
}
