using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общее целочисленное преобразование центров пикселей для физического растрового вывода без потерь, отдельное от краевых координат просмотра.</summary>
internal static class NativePixelGeometry
{
    /// <summary>Обращает исходную ориентацию TIFF нормализованных центров пикселей; обрезка и пользовательские преобразования должны быть обработаны отдельно заранее.</summary>
    /// <remarks>Shared by physical TIFF output and TIFF-to-PDF source rows. Raw dimensions and orientation
    /// come from confirmed native facts; no point-edge rounding, density inference or pixel allocation.</remarks>
    internal static (int X, int Y) ToRawTiffSource(NativeTiffPage original, int x, int y) => original.Orientation switch
    {
        1 => (x, y),
        2 => (original.RawWidth - 1 - x, y),
        3 => (original.RawWidth - 1 - x, original.RawHeight - 1 - y),
        4 => (x, original.RawHeight - 1 - y),
        5 => (y, x),
        6 => (y, original.RawHeight - 1 - x),
        7 => (original.RawWidth - 1 - y, original.RawHeight - 1 - x),
        8 => (original.RawWidth - 1 - y, x),
        _ => throw new FileMetadataMismatchException()
    };

    /// <summary>Обращает четверти оборота и отражения редактора и добавляет проверенную целочисленную обрезку; затем вызывающая сторона учитывает закодированную ориентацию источника.</summary>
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
