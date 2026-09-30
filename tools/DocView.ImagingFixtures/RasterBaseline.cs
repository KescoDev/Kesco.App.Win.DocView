using BitMiracle.LibTiff.Classic;
using DocView.Imaging.Contracts;

namespace DocView.ImagingFixtures;

/// <summary>Measurement-only full-page baseline for the generated opaque, orientation-one TIFF corpus.</summary>
/// <remarks>Deliberately allocates the entire page to compare time/memory with the bounded worker pipeline. Never used by the application.</remarks>
public static class RasterBaseline
{
    /// <summary>Returns the same bilinear 1600-edge BGRA rendition as the bounded decoder for generated RGB fixtures.</summary>
    public static PageFrame Render(string path)
    {
        using var file = Tiff.Open(path, "r");
        int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if ((long)width * height > 30_000_000) throw new ArgumentException("Baseline is limited to the generated corpus.");
        int[] raster = new int[checked(width * height)];
        if (!file.ReadRGBAImageOriented(width, height, raster, Orientation.TOPLEFT)) throw new InvalidDataException();
        var size = PageProtocol.Fit(width, height, 1600, 1600); byte[] pixels = new byte[size.Width * size.Height * 4];
        for (int y = 0; y < size.Height; y++)
        for (int x = 0; x < size.Width; x++)
        {
            double sx = Math.Clamp((x + 0.5) / size.Width * width - 0.5, 0, width - 1), sy = Math.Clamp((y + 0.5) / size.Height * height - 0.5, 0, height - 1);
            int x0 = (int)sx, y0 = (int)sy, x1 = Math.Min(x0 + 1, width - 1), y1 = Math.Min(y0 + 1, height - 1);
            double fx = sx - x0, fy = sy - y0;
            for (int channel = 0; channel < 3; channel++)
            {
                int shift = (2 - channel) * 8;
                double top = ((raster[y0 * width + x0] >> shift) & 255) * (1 - fx) + ((raster[y0 * width + x1] >> shift) & 255) * fx;
                double bottom = ((raster[y1 * width + x0] >> shift) & 255) * (1 - fx) + ((raster[y1 * width + x1] >> shift) & 255) * fx;
                pixels[(y * size.Width + x) * 4 + channel] = (byte)Math.Clamp((int)Math.Round(top * (1 - fy) + bottom * fy), 0, 255);
            }
            pixels[(y * size.Width + x) * 4 + 3] = 255;
        }
        return new(file.NumberOfDirectories(), size.Width, size.Height, pixels, 0);
    }
}
