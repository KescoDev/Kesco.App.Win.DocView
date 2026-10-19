using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Sealed canonical BMP24 source for lossless tile conversion, independent of display codecs.</summary>
/// <remarks>The TIFF conversion writer owns/disposes its read guard; monochrome preview borrows PageDecoder's
/// guard and never closes it. Admission rejects palettes, profiles,
/// alpha, compressed/extended headers and hidden trailing data instead of silently reducing them to RGB8.
/// Window reads retain at most one tile's BGR samples; mono preview retains two source crop rows.
/// Neither path allocates a complete source page or treats a display buffer as the save master.</remarks>
internal sealed class BmpNativeOutputSource : IRasterTiffOutputSource, IRasterMonochromeSource
{
    private readonly Stream guard;
    private readonly bool ownsGuard;
    private readonly int width, height, stride;
    private readonly bool bottomUp;
    private readonly double? dpiX, dpiY;

    private BmpNativeOutputSource(Stream guard, bool ownsGuard, int width, int height, bool bottomUp, int stride, double? dpiX, double? dpiY)
    { this.guard = guard; this.ownsGuard = ownsGuard; this.width = width; this.height = height; this.bottomUp = bottomUp; this.stride = stride; this.dpiX = dpiX; this.dpiY = dpiY; }

    /// <summary>Inspected normalized geometry for the mono preview, without loading pixels or inventing a density.</summary>
    public RasterEncodedPage Encoded => new(width, height, 1);

    /// <summary>Acquires an owned read guard and verifies the exact source hash before reading one bounded header.</summary>
    internal static BmpNativeOutputSource Open(NativeOutputSource source, byte[] buffer, CancellationToken token)
    {
        var guard = File.Open(source.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (guard.Length != source.ExpectedBytes || !StringComparer.OrdinalIgnoreCase.Equals(ClassicTiffOutputSource.Hash(guard, buffer, token), source.Sha256))
                throw new FileMetadataMismatchException();
            return ReadHeader(guard, ownsGuard: true, token);
        }
        catch { guard.Dispose(); throw; }
    }

    /// <summary>Borrows the preview owner's seekable protected stream; only the canonical header/length is read, no whole-file hash per viewport.</summary>
    internal static BmpNativeOutputSource Borrow(Stream guard, CancellationToken token)
    {
        if (!guard.CanRead || !guard.CanSeek) throw new ArgumentException("Invalid BMP source guard.");
        return ReadHeader(guard, ownsGuard: false, token);
    }

    /// <summary>One shared bounded admission for output and preview; ownership is transferred only after the complete header is accepted.</summary>
    private static BmpNativeOutputSource ReadHeader(Stream guard, bool ownsGuard, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        guard.Position = 0; Span<byte> header = stackalloc byte[54]; guard.ReadExactly(header);
        int width = BinaryPrimitives.ReadInt32LittleEndian(header[18..]), signedHeight = BinaryPrimitives.ReadInt32LittleEndian(header[22..]);
        int x = BinaryPrimitives.ReadInt32LittleEndian(header[38..]), y = BinaryPrimitives.ReadInt32LittleEndian(header[42..]);
        if (!header[..2].SequenceEqual("BM"u8) || BinaryPrimitives.ReadUInt32LittleEndian(header[2..]) != guard.Length ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[6..]) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(header[10..]) != 54 ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[14..]) != 40 || width is < 1 or > 200000 || signedHeight is < -200000 or 0 or > 200000 ||
            BinaryPrimitives.ReadUInt16LittleEndian(header[26..]) != 1 || BinaryPrimitives.ReadUInt16LittleEndian(header[28..]) != 24 ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[30..]) != 0 || x < 0 || y < 0 ||
            BinaryPrimitives.ReadUInt32LittleEndian(header[46..]) != 0 || BinaryPrimitives.ReadUInt32LittleEndian(header[50..]) != 0)
            throw new UnsupportedDocumentFeaturesException();
        int height = Math.Abs(signedHeight), stride = checked((width * 3 + 3) & ~3);
        long samples = (long)stride * height; uint declared = BinaryPrimitives.ReadUInt32LittleEndian(header[34..]);
        if ((long)width * height > RasterEncodedPage.MaximumPixels || samples + 54 != guard.Length || declared != 0 && declared != samples)
            throw new UnsupportedDocumentFeaturesException();
        return new(guard, ownsGuard, width, height, signedHeight > 0, stride, x == 0 ? null : x * 0.0254, y == 0 ? null : y * 0.0254);
    }

    /// <summary>Rechecks previously inspected facts; storage row order is not a second EXIF rotation.</summary>
    public void Confirm(NativeEditingPage page)
    {
        if (page.Raster != new NativeRasterPage(width, height, 1, dpiX, dpiY)) throw new FileMetadataMismatchException();
        page.Raster.Validate(page);
    }

    /// <summary>Fills a top-down BGR window; caller owns the bounded buffer and must not retain unfilled trailing bytes as pixels.</summary>
    public void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        if (left < 0 || top < 0 || columns is < 1 or > 256 || rows is < 1 or > 256 || left + columns > width || top + rows > height ||
            target.Length < checked(columns * rows * 3)) throw new ArgumentException("Invalid BMP source window.");
        int rowBytes = columns * 3;
        for (int row = 0; row < rows; row++)
        {
            ReadRow(left, top + row, columns, target.AsSpan(row * rowBytes, rowBytes), token);
        }
    }

    /// <summary>Reads one contiguous crop row into the caller's ≤600 KiB buffer; bottom-up storage is normalized without per-pixel seeks.</summary>
    public void ReadRow(int left, int top, int columns, Span<byte> target, CancellationToken token)
    {
        if (left < 0 || top < 0 || top >= height || columns < 1 || columns > width - left || target.Length != checked(columns * 3))
            throw new ArgumentException("Invalid BMP source row.");
        token.ThrowIfCancellationRequested(); int sourceY = bottomUp ? height - 1 - top : top;
        guard.Position = 54 + (long)sourceY * stride + left * 3L; guard.ReadExactly(target);
    }

    /// <inheritdoc/>
    public bool SupportsMonochrome => true;
    /// <summary>Direct file-window reads own no decoded page buffer; the source guard remains open.</summary>
    public void ReleasePixels() { }

    /// <summary>Releases only an owned conversion guard; the preview borrow remains open for its PageDecoder owner. No file mutation.</summary>
    public void Dispose() { if (ownsGuard) guard.Dispose(); }
}
