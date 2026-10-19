using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Явное преобразование и упаковка отсчётов вывода BMP в TIFF; заметки Keep отдельны, заметки Burn сохраняют собственные цвета.</summary>
public static partial class RasterTiffDocumentOutputWriter
{
    /// <summary>Для цветных слоёв после монохромного преобразования основы Burn требует RGB8; без включения слоёв монохромный вывод использует исходные серые отсчёты и упакованные биты.</summary>
    private static TiffSampleLayout Layout(NativeOutputPage page) =>
        page.Annotations == NativeAnnotationOutput.Burn || !NativePixelColorConversion.IsMonochrome(page.Color)
            ? new(8, 3, 2, 1, 1) : new(page.Color == NativePixelColor.BlackWhite ? 1 : 8, 1, 1, 1, 1);

    /// <summary>Меняет только допустимые фактические пиксели RGB до рисования слоёв; нулевое заполнение плитки не меняется.</summary>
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

    /// <summary>Упаковывает преобразованные скалярные отсчёты в UINT MINISBLACK, для чёрно-белого — старшим битом вперёд, с однозначным нулевым заполнением краёв плитки.</summary>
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
