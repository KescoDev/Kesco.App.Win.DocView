using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Монохромный просмотр растра с преобразованием исходных отсчётов до билинейного изменения размера видимой области.</summary>
/// <remarks>PageDecoder owns the guarded stream and lends its normalized row reader. At most two crop
/// rows (≤1.2 MB), viewport taps and one BGRA frame plus its transformed frame are held here. BMP uses direct
/// file reads; JPEG owns a separate bounded decode scratch. The owning worker enforces the deadline;
/// no native/UI resources, private file copies, cache entries or source mutation belong to this adapter.</remarks>
internal static class RasterMonochromePreview
{
    /// <summary>Передаёт ограниченный непрозрачный кадр BGRA композиции просмотра и аннотаций; новые заметки сохраняют собственные цвета.</summary>
    internal static PageFrame Render(PageRequest request, IRasterMonochromeSource source, CancellationToken token = default)
    {
        if (request.PageIndex != 0 || request.ExpectedPages > 1 || !NativePixelColorConversion.IsMonochrome(request.Color))
            throw new UnsupportedDocumentFeaturesException();
        var encoded = source.Encoded;
        int sourceWidth = encoded.Orientation >= 5 ? encoded.Height : encoded.Width;
        int sourceHeight = encoded.Orientation >= 5 ? encoded.Width : encoded.Height;
        var crop = request.Region ?? new PageRenderRegion(0, 0, sourceWidth, sourceHeight);
        crop.ValidateWithin(sourceWidth, sourceHeight, integralPixels: true);
        bool transpose = request.QuarterTurns % 2 != 0;
        var size = PageProtocol.Fit(transpose ? crop.Height : crop.Width, transpose ? crop.Width : crop.Height, request.MaxWidth, request.MaxHeight);
        int width = transpose ? size.Height : size.Width, height = transpose ? size.Width : size.Height;
        int columns = (int)crop.Width, rows = (int)crop.Height;
        byte[] first = new byte[columns * 3], second = new byte[columns * 3], pixels = new byte[checked(width * height * 4)];
        int firstRow = -1, secondRow = -1;
        var taps = new (int First, int Second, double Fraction)[width];
        for (int x = 0; x < width; x++)
        {
            token.ThrowIfCancellationRequested();
            double coordinate = Math.Clamp((x + 0.5) / width * columns - 0.5, 0, columns - 1);
            int floor = (int)coordinate; taps[x] = (floor, Math.Min(floor + 1, columns - 1), coordinate - floor);
        }
        byte Sample(byte[] row, int x) => NativePixelColorConversion.Convert(row[x * 3 + 2], row[x * 3 + 1], row[x * 3], request.Color);
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested();
            double coordinate = Math.Clamp((y + 0.5) / height * rows - 0.5, 0, rows - 1);
            int y0 = (int)coordinate, y1 = Math.Min(y0 + 1, rows - 1); double fraction = coordinate - y0;
            if (secondRow == y0) { (first, second) = (second, first); (firstRow, secondRow) = (secondRow, firstRow); }
            if (firstRow != y0) { source.ReadRow((int)crop.X, (int)crop.Y + y0, columns, first, token); firstRow = y0; }
            if (y1 != y0 && secondRow != y1) { source.ReadRow((int)crop.X, (int)crop.Y + y1, columns, second, token); secondRow = y1; }
            var lower = y1 == y0 ? first : second;
            for (int x = 0; x < width; x++)
            {
                var tap = taps[x];
                double upper = Sample(first, tap.First) * (1 - tap.Fraction) + Sample(first, tap.Second) * tap.Fraction;
                double bottom = Sample(lower, tap.First) * (1 - tap.Fraction) + Sample(lower, tap.Second) * tap.Fraction;
                byte value = (byte)Math.Clamp((int)Math.Round(upper * (1 - fraction) + bottom * fraction), 0, 255);
                int offset = (y * width + x) * 4;
                pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = value; pixels[offset + 3] = 255;
            }
        }
        return new(1, size.Width, size.Height, PreviewPixelTransform.Apply(pixels, width, height, request.QuarterTurns, crop.FlipX, crop.FlipY), 0);
    }
}

/// <summary>Заимствованный защищённый источник строк, общий для канонического BMP и допустимого монохромного JPEG; не кэшированный кадр отображения.</summary>
internal interface IRasterMonochromeSource : IDisposable
{
    /// <summary>Исходные необработанные размеры и ориентация; сами отсчёты строк используют нормализованную сетку.</summary>
    RasterEncodedPage Encoded { get; }
    /// <summary>Заполняет нормализованную строку обрезки BGR не более 600 КиБ; вызывающая сторона владеет точно размеренным назначением, читатель — источником и декодером.</summary>
    void ReadRow(int left, int top, int columns, Span<byte> target, CancellationToken token);
}
