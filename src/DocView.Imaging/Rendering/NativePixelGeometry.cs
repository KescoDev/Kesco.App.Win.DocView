using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Shared integer pixel-centre mapping for lossless physical raster output, separate from preview edge coordinates.</summary>
internal static class NativePixelGeometry
{
    /// <summary>Undoes editor quarter turns/flips and adds the validated integral crop; caller then handles encoded source orientation.</summary>
    internal static (int X, int Y) ToNormalizedSource(PageRenderRegion crop, int turns, int x, int y)
    {
        int width = checked((int)crop.Width), height = checked((int)crop.Height);
        (int X, int Y) point = turns switch
        {
            0 => (x, y),
            1 => (y, height - 1 - x),
            2 => (width - 1 - x, height - 1 - y),
            3 => (width - 1 - y, x),
            _ => throw new ArgumentException("Invalid native raster rotation.")
        };
        return (checked((int)crop.X) + (crop.FlipX ? width - 1 - point.X : point.X),
            checked((int)crop.Y) + (crop.FlipY ? height - 1 - point.Y : point.Y));
    }
}
