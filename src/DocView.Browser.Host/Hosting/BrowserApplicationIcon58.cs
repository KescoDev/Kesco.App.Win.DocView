using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DocView.Browser.Host;

/// <summary>Исходная архивная иконка ICO с несколькими размерами, встроенная ресурсами проекта браузера.</summary>
internal static class BrowserApplicationIcon58
{
    internal static ImageSource Source { get; } = Load();
    private static ImageSource Load()
    {
        using var stream = typeof(BrowserApplicationIcon58).Assembly.GetManifestResourceStream("DocView.Browser.Icon")
            ?? throw new InvalidDataException("The original DocView browser icon resource is missing.");
        var image = BitmapFrame.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        image.Freeze(); return image;
    }
}
