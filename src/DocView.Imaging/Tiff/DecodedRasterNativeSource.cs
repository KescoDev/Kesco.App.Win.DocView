using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Защищённый допустимый JPEG или непрозрачный PNG8, нормализованный в заимствованные строки и окна BGR для вывода TIFF и монохромного просмотра.</summary>
/// <remarks>Writer owns the guard/shared scratch; preview borrows PageDecoder's guard and owns only its scratch.
/// Selected encoding or mono preview decodes once per page, within 32M pixels/128 MB. EXIF normalization occurs
/// in row reads; user crop/flips/rotation remain in the common renderer/writer. No global pixel cache or file clone.</remarks>
internal sealed class DecodedRasterNativeSource(FileStream guard, string format, NativeRasterPage raw, INativeRasterPixelDecoder decoder,
    RasterTiffDecodeBuffer scratch, bool ownsGuard = true, bool ownsScratch = false) : IRasterTiffOutputSource, IRasterMonochromeSource
{
    private Memory<byte> pixels;
    private bool disposed;
    /// <inheritdoc/>
    public bool SupportsMonochrome => true;
    /// <inheritdoc/>
    public RasterEncodedPage Encoded => new(raw.RawWidth, raw.RawHeight, raw.Orientation);

    /// <summary>Передаёт собственное удержание источника только после успешных проверок точного хеша, кодека, плотности и допуска закодированного цвета.</summary>
    internal static DecodedRasterNativeSource Open(NativeOutputSource source, byte[] buffer, INativeRasterPixelDecoder decoder,
        RasterTiffDecodeBuffer scratch, CancellationToken token)
    {
        var guard = File.Open(source.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            string format = NativeSourceFormat.FromPath(source.FilePath) ?? throw new UnsupportedDocumentFeaturesException();
            if (guard.Length != source.ExpectedBytes || guard.Length > NativeRasterDecodeLimits.MaximumEncodedBytes(format) ||
                !StringComparer.OrdinalIgnoreCase.Equals(ClassicTiffOutputSource.Hash(guard, buffer, token), source.Sha256))
                throw new FileMetadataMismatchException();
            return ReadSource(guard, format, decoder, scratch, ownsGuard: true, token);
        }
        catch { guard.Dispose(); throw; }
    }

    /// <summary>Заимствует защищённый источник PageDecoder без хеширования всего файла на каждую видимую область; владеет только временной памятью этой отрисовки.</summary>
    internal static DecodedRasterNativeSource Borrow(FileStream guard, string format, INativeRasterPixelDecoder decoder, CancellationToken token)
        => ReadSource(guard, format, decoder, null, ownsGuard: false, token);

    /// <summary>Предоставляет уже проверенный по хешу источник средства записи PDF и общую временную память для явного встраивания обрезанного или монохромного JPEG.</summary>
    /// <remarks>Caller keeps both guard and scratch alive through output verification. This adapter rechecks
    /// codec/color/density but owns neither borrowed resource; ReleasePixels ends each sequential page borrow.</remarks>
    internal static DecodedRasterNativeSource Borrow(FileStream guard, string format, INativeRasterPixelDecoder decoder,
        RasterTiffDecodeBuffer scratch, CancellationToken token) => ReadSource(guard, format, decoder, scratch, ownsGuard: false, token);

    /// <summary>Общий допуск кодека, плотности и цвета; проверки контейнера и профиля PNG предшествуют созданию кодека, JPEG сохраняет исходные сведения EXIF.</summary>
    private static DecodedRasterNativeSource ReadSource(FileStream guard, string format, INativeRasterPixelDecoder decoder,
        RasterTiffDecodeBuffer? scratch, bool ownsGuard, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var admitted = format == "PNG" ? NativePngColorAdmission.Inspect(guard, token) : null;
        var encoded = decoder.Inspect(guard, format); encoded.Validate();
        if (admitted is not null && admitted != encoded) throw new FileMetadataMismatchException();
        var density = RasterDensityReader.Read(guard, format);
        var raw = new NativeRasterPage(encoded.Width, encoded.Height, encoded.Orientation, density.X, density.Y);
        if (format == "JPG") NativeJpegColorAdmission.Validate(guard, raw, token);
        return new(guard, format, raw, decoder, scratch ?? new(checked(raw.RawWidth * raw.RawHeight * 4)), ownsGuard, ownsScratch: scratch is null);
    }

    /// <inheritdoc/>
    public void Confirm(NativeEditingPage page)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (page.Raster != raw) throw new FileMetadataMismatchException();
        raw.Validate(page);
    }

    /// <inheritdoc/>
    public void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        int width = raw.Orientation >= 5 ? raw.RawHeight : raw.RawWidth, height = raw.Orientation >= 5 ? raw.RawWidth : raw.RawHeight;
        if (left < 0 || top < 0 || columns is < 1 or > 256 || rows is < 1 or > 256 || left + columns > width || top + rows > height ||
            target.Length < columns * rows * 3) throw new ArgumentException("Invalid decoded raster source window.");
        for (int row = 0; row < rows; row++) ReadRow(left, top + row, columns, target.AsSpan(row * columns * 3, columns * 3), token);
    }

    /// <inheritdoc/>
    public void ReadRow(int left, int top, int columns, Span<byte> target, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int width = raw.Orientation >= 5 ? raw.RawHeight : raw.RawWidth, height = raw.Orientation >= 5 ? raw.RawWidth : raw.RawHeight;
        if (left < 0 || top < 0 || top >= height || columns < 1 || columns > width - left || target.Length != checked(columns * 3))
            throw new ArgumentException("Invalid decoded raster source row.");
        token.ThrowIfCancellationRequested();
        if (pixels.IsEmpty)
        {
            var borrowed = scratch.Borrow(checked(raw.RawWidth * raw.RawHeight * 4));
            decoder.Decode(guard, format, Encoded, borrowed, token); pixels = borrowed;
        }
        var samples = pixels.Span;
        for (int column = 0; column < columns; column++)
        {
            if ((column & 4095) == 0) token.ThrowIfCancellationRequested();
            int x = left + column, y = top;
            (int sourceX, int sourceY) = raw.Orientation switch
            {
                2 => (raw.RawWidth - 1 - x, y),
                3 => (raw.RawWidth - 1 - x, raw.RawHeight - 1 - y),
                4 => (x, raw.RawHeight - 1 - y),
                5 => (y, x),
                6 => (y, raw.RawHeight - 1 - x),
                7 => (raw.RawWidth - 1 - y, raw.RawHeight - 1 - x),
                8 => (raw.RawWidth - 1 - y, x),
                _ => (x, y)
            };
            int input = (sourceY * raw.RawWidth + sourceX) * 4, output = column * 3;
            if (samples[input + 3] != 255) throw new UnsupportedDocumentFeaturesException();
            samples.Slice(input, 3).CopyTo(target.Slice(output, 3));
        }
    }

    /// <inheritdoc/>
    public void ReleasePixels() => pixels = default;
    /// <summary>Освобождает только собственные ресурсы: удержание записи либо временную память просмотра; заимствованный источник и общая память сохраняют отдельного владельца.</summary>
    public void Dispose()
    { if (disposed) return; disposed = true; ReleasePixels(); if (ownsScratch) scratch.Dispose(); if (ownsGuard) guard.Dispose(); }
}
