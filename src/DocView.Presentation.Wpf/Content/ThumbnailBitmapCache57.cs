using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Wpf;

/// <summary>Lane-owned weak projection of immutable frames. Core LRU/visible ownership bounds live keys;
/// this table never retains an evicted frame, source authority, page identity or worker.</summary>
internal sealed class ThumbnailBitmapCache57
{
    private readonly ConditionalWeakTable<PageFrame, BitmapSource> images = new();
    internal long Creations { get; private set; }
    internal long Hits { get; private set; }
    internal BitmapSource Get(PageFrame frame)
    {
        if (images.TryGetValue(frame, out var ready)) { Hits++; return ready; }
        var bitmap = BitmapSource.Create(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null, frame.Pixels, frame.Width * 4);
        bitmap.Freeze(); images.Add(frame, bitmap); Creations++; return bitmap;
    }
    internal void Clear() => images.Clear();
}
