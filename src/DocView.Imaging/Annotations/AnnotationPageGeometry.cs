using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общее преобразование краёв источника для просмотра аннотаций и включения в плиточный растр, исключающее разные правила обрезки, отражения и поворота.</summary>
internal static class AnnotationPageGeometry
{
    /// <summary>Объединяет обрезку, отражения исходных осей и поворот по часовой стрелке; выходные размеры могут описывать уменьшенный просмотр и исходную страницу.</summary>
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
