using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Shared source-edge map for annotation preview and tiled Burn, avoiding independent crop/flip/rotation conventions.</summary>
internal static class AnnotationPageGeometry
{
    /// <summary>Composes crop, original-axis flips and clockwise rotation; output dimensions can represent a scaled preview or native page.</summary>
    internal static AnnotationRasterTransform Map(PageRenderRegion region, int turns, int width, int height)
    {
        (double X, double Y) Transform(double x, double y)
        {
            x -= region.X; y -= region.Y;
            if (region.FlipX) x = region.Width - x; if (region.FlipY) y = region.Height - y;
            (x, y) = turns switch { 1 => (region.Height - y, x), 2 => (region.Width - x, region.Height - y), 3 => (y, region.Width - x), _ => (x, y) };
            return (x * width / (turns % 2 == 0 ? region.Width : region.Height), y * height / (turns % 2 == 0 ? region.Height : region.Width));
        }
        var origin = Transform(0, 0); var xAxis = Transform(1, 0); var yAxis = Transform(0, 1);
        return new(xAxis.X - origin.X, xAxis.Y - origin.Y, yAxis.X - origin.X, yAxis.Y - origin.Y, origin.X, origin.Y);
    }
}
