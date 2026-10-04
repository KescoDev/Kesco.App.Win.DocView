using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Sealed admitted JPEG source normalized into borrowed BGR tile windows for native TIFF output.</summary>
/// <remarks>The writer owns the guard; one shared ≤128 MB decode scratch belongs to the whole output operation.
/// Only selected-page encoding decodes pixels, once per page. EXIF normalization happens in ReadWindow;
/// user crop/flips/rotation happen in the common tile writer. No encoded-file clone, UI or global pixel cache.</remarks>
internal sealed class JpegNativeOutputSource(FileStream guard, NativeRasterPage raw, INativeRasterPixelDecoder decoder,
    RasterTiffDecodeBuffer scratch) : IRasterTiffOutputSource
{
    private Memory<byte> pixels;
    /// <inheritdoc/>
    public bool SupportsMonochrome => false;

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
            token.ThrowIfCancellationRequested(); var encoded = decoder.Inspect(guard, "JPG"); encoded.Validate();
            var density = RasterDensityReader.Read(guard, "JPG");
            var raw = new NativeRasterPage(encoded.Width, encoded.Height, encoded.Orientation, density.X, density.Y);
            NativeJpegColorAdmission.Validate(guard, raw, token);
            return new(guard, raw, decoder, scratch);
        }
        catch { guard.Dispose(); throw; }
    }

    /// <inheritdoc/>
    public void Confirm(NativeEditingPage page)
    {
        if (page.Raster != raw) throw new FileMetadataMismatchException();
        raw.Validate(page);
    }

    /// <inheritdoc/>
    public void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        int width = raw.Orientation >= 5 ? raw.RawHeight : raw.RawWidth, height = raw.Orientation >= 5 ? raw.RawWidth : raw.RawHeight;
        if (left < 0 || top < 0 || columns is < 1 or > 256 || rows is < 1 or > 256 || left + columns > width || top + rows > height ||
            target.Length < columns * rows * 3) throw new ArgumentException("Invalid JPEG source window.");
        token.ThrowIfCancellationRequested();
        if (pixels.IsEmpty)
        {
            var borrowed = scratch.Borrow(checked(raw.RawWidth * raw.RawHeight * 4));
            decoder.Decode(guard, "JPG", new(raw.RawWidth, raw.RawHeight, raw.Orientation), borrowed, token);
            pixels = borrowed;
        }
        var samples = pixels.Span;
        for (int row = 0; row < rows; row++)
        {
            token.ThrowIfCancellationRequested();
            for (int column = 0; column < columns; column++)
            {
                int x = left + column, y = top + row;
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
                int input = (sourceY * raw.RawWidth + sourceX) * 4, output = (row * columns + column) * 3;
                if (samples[input + 3] != 255) throw new UnsupportedDocumentFeaturesException();
                samples.Slice(input, 3).CopyTo(target.AsSpan(output, 3));
            }
        }
    }

    /// <inheritdoc/>
    public void ReleasePixels() => pixels = default;
    /// <summary>Closes only this source guard; the writer separately clears its shared scratch after all closed-output checks.</summary>
    public void Dispose() { ReleasePixels(); guard.Dispose(); }
}
