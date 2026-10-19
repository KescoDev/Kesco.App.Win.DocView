using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Точная ограниченная перестановка BGRA просмотра; не меняет и не преобразует исходные пиксели документа.</summary>
/// <remarks>Used only inside the isolated worker after native PDF crop rendering. Original-axis flips precede
/// clockwise quarter turns. Owns at most one additional display buffer; the input remains caller-owned.</remarks>
internal static class PreviewPixelTransform
{
    internal static byte[] Apply(byte[] source, int width, int height, int quarterTurns, bool flipX, bool flipY, IPreviewPixelAccelerator? accelerator = null)
    {
        if (quarterTurns == 0 && !flipX && !flipY) return source;
        if (accelerator?.TryTransform(source, width, height, 1, quarterTurns, flipX, flipY, out var accelerated) == true) return accelerated!;
        int outputWidth = quarterTurns % 2 == 0 ? width : height;
        var output = new byte[source.Length];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                int ox = flipX ? width - 1 - x : x, oy = flipY ? height - 1 - y : y;
                (ox, oy) = quarterTurns switch { 1 => (height - 1 - oy, ox), 2 => (width - 1 - ox, height - 1 - oy), 3 => (oy, width - 1 - ox), _ => (ox, oy) };
                Buffer.BlockCopy(source, (y * width + x) * 4, output, (oy * outputWidth + ox) * 4, 4);
            }
        return output;
    }
}
