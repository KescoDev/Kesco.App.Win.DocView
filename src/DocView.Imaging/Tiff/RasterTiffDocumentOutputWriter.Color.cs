using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Explicit sample conversion/packing for BMP TIFF output; Keep notes remain separate and Burn notes retain their own colours.</summary>
public static partial class RasterTiffDocumentOutputWriter
{
    /// <summary>Burn requires RGB8 to represent coloured layers after mono base conversion; unburned mono uses native gray/packed bits.</summary>
    private static TiffSampleLayout Layout(NativeOutputPage page) =>
        page.Annotations == NativeAnnotationOutput.Burn || NativeOutputOverlays.Has(page) || !NativePixelColorConversion.IsMonochrome(page.Color)
            ? new(8, 3, 2, 1, 1) : new(page.Color == NativePixelColor.BlackWhite ? 1 : 8, 1, 1, 1, 1);

    /// <summary>Changes only admitted actual RGB pixels before drawing layers; zero tile padding is untouched.</summary>
    private static void ConvertBase(byte[] pixels, NativePixelColor color, int columns, int rows, CancellationToken token)
    {
        if (!NativePixelColorConversion.IsMonochrome(color)) return;
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < columns; x++)
            {
                int offset = (y * Tile + x) * 3;
                byte value = NativePixelColorConversion.Convert(pixels[offset], pixels[offset + 1], pixels[offset + 2], color);
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = value;
            }
        }
    }

    /// <summary>Packs converted scalar samples into UINT MINISBLACK, MSB-first for BW, with deterministic zero tile-edge padding.</summary>
    private static void PackMonochrome(byte[] pixels, byte[] target, int bits, int columns, int rows, CancellationToken token)
    {
        Array.Clear(target); int stride = Tile * bits / 8;
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < columns; x++)
            {
                byte value = pixels[(y * Tile + x) * 3];
                if (bits == 8) target[y * stride + x] = value;
                else if (value != 0) target[y * stride + x / 8] |= (byte)(1 << (7 - x % 8));
            }
        }
    }
}
