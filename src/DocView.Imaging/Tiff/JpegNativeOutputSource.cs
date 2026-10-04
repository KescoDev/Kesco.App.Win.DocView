using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Sealed admitted JPEG source normalized into borrowed BGR rows/windows for native TIFF or mono preview.</summary>
/// <remarks>Writer owns the guard/shared scratch; preview borrows PageDecoder's guard and owns only its scratch.
/// Selected encoding or mono preview decodes once per page, within 32M pixels/128 MB. EXIF normalization occurs
/// in row reads; user crop/flips/rotation remain in the common renderer/writer. No global pixel cache or file clone.</remarks>
internal sealed class JpegNativeOutputSource(FileStream guard, NativeRasterPage raw, INativeRasterPixelDecoder decoder,
    RasterTiffDecodeBuffer scratch, bool ownsGuard = true, bool ownsScratch = false) : IRasterTiffOutputSource, IRasterMonochromeSource
{
    private Memory<byte> pixels;
    private bool disposed;
    /// <inheritdoc/>
    public bool SupportsMonochrome => true;
    /// <inheritdoc/>
    public RasterEncodedPage Encoded => new(raw.RawWidth, raw.RawHeight, raw.Orientation);

    /// <summary>Transfers an owned source guard only after exact hash, codec/density and bounded encoded-color admission succeed.</summary>
    internal static JpegNativeOutputSource Open(NativeOutputSource source, byte[] buffer, INativeRasterPixelDecoder decoder,
        RasterTiffDecodeBuffer scratch, CancellationToken token)
    {
        var guard = File.Open(source.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (guard.Length != source.ExpectedBytes || guard.Length > PdfJpegSource.MaximumEncodedBytes ||
                !StringComparer.OrdinalIgnoreCase.Equals(ClassicTiffOutputSource.Hash(guard, buffer, token), source.Sha256))
                throw new FileMetadataMismatchException();
            return ReadSource(guard, decoder, scratch, ownsGuard: true, token);
        }
        catch { guard.Dispose(); throw; }
    }

    /// <summary>Borrows PageDecoder's protected guard without a whole-file hash per viewport; owns only this render's scratch.</summary>
    internal static JpegNativeOutputSource Borrow(FileStream guard, INativeRasterPixelDecoder decoder, CancellationToken token)
        => ReadSource(guard, decoder, null, ownsGuard: false, token);

    /// <summary>Shared codec/density/color admission; raw EXIF facts stay intact while rows use their normalized grid.</summary>
    private static JpegNativeOutputSource ReadSource(FileStream guard, INativeRasterPixelDecoder decoder,
        RasterTiffDecodeBuffer? scratch, bool ownsGuard, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var encoded = decoder.Inspect(guard, "JPG"); encoded.Validate();
        var density = RasterDensityReader.Read(guard, "JPG");
        var raw = new NativeRasterPage(encoded.Width, encoded.Height, encoded.Orientation, density.X, density.Y);
        NativeJpegColorAdmission.Validate(guard, raw, token);
        return new(guard, raw, decoder, scratch ?? new(checked(raw.RawWidth * raw.RawHeight * 4)), ownsGuard, ownsScratch: scratch is null);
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
            target.Length < columns * rows * 3) throw new ArgumentException("Invalid JPEG source window.");
        for (int row = 0; row < rows; row++) ReadRow(left, top + row, columns, target.AsSpan(row * columns * 3, columns * 3), token);
    }

    /// <inheritdoc/>
    public void ReadRow(int left, int top, int columns, Span<byte> target, CancellationToken token)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int width = raw.Orientation >= 5 ? raw.RawHeight : raw.RawWidth, height = raw.Orientation >= 5 ? raw.RawWidth : raw.RawHeight;
        if (left < 0 || top < 0 || top >= height || columns < 1 || columns > width - left || target.Length != checked(columns * 3))
            throw new ArgumentException("Invalid JPEG source row.");
        token.ThrowIfCancellationRequested();
        if (pixels.IsEmpty)
        {
            var borrowed = scratch.Borrow(checked(raw.RawWidth * raw.RawHeight * 4));
            decoder.Decode(guard, "JPG", Encoded, borrowed, token); pixels = borrowed;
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
    /// <summary>Releases only owned resources: writer guard or preview scratch; borrowed guard/shared scratch keep their separate owner.</summary>
    public void Dispose()
    { if (disposed) return; disposed = true; ReleasePixels(); if (ownsScratch) scratch.Dispose(); if (ownsGuard) guard.Dispose(); }
}
