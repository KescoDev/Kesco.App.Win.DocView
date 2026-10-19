using DocView.Application;
using DocView.Imaging.Contracts;

namespace DocView.Presentation.Core;

/// <summary>Ограниченное преобразование неизменяемой базовой миниатюры только для отображения без обращения к файлам и БД.</summary>
internal static class ThumbnailRasterRotation60
{
    internal static PageFrame Rotate(PageFrame source, int turns)
    {
        if (turns == 0) return source;
        if (source.Purpose != PageRenderPurpose.Thumbnail || source.Width is < 1 or > ThumbnailProfile.Width || source.Height is < 1 or > ThumbnailProfile.Height ||
            source.Pixels.Length != source.Width * source.Height * 4 || turns is < 0 or > 3)
            throw new InvalidDataException("Invalid base thumbnail rotation.");
        int rw = turns % 2 == 0 ? source.Width : source.Height, rh = turns % 2 == 0 ? source.Height : source.Width;
        double scale = Math.Min(1, Math.Min((double)ThumbnailProfile.Width / rw, (double)ThumbnailProfile.Height / rh));
        int width = Math.Max(1, (int)Math.Round(rw * scale)), height = Math.Max(1, (int)Math.Round(rh * scale));
        var pixels = new byte[width * height * 4];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
        {
            int rx = Math.Min(rw - 1, (int)((x + .5) * rw / width)), ry = Math.Min(rh - 1, (int)((y + .5) * rh / height));
            (int sx, int sy) = turns switch {
                1 => (ry, source.Height - 1 - rx), 2 => (source.Width - 1 - rx, source.Height - 1 - ry),
                _ => (source.Width - 1 - ry, rx)
            };
            source.Pixels.AsSpan((sy * source.Width + sx) * 4, 4).CopyTo(pixels.AsSpan((y * width + x) * 4, 4));
        }
        return source with { Width = width, Height = height, Pixels = pixels, DecodeMilliseconds = 0,
            SourceGeometry = source.SourceGeometry is { } geometry ? geometry with { QuarterTurns = (geometry.QuarterTurns + turns) % 4 } : null };
    }
}
