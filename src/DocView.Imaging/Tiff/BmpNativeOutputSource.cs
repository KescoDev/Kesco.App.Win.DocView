using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Sealed canonical BMP24 source for lossless tile conversion, independent of display codecs.</summary>
/// <remarks>The TIFF conversion writer owns/disposes this read guard. Admission rejects palettes, profiles,
/// alpha, compressed/extended headers and hidden trailing data instead of silently reducing them to RGB8.
/// Window reads retain at most one tile's BGR samples, never a complete page or preview buffer.</remarks>
internal sealed class BmpNativeOutputSource : IDisposable
{
    private readonly FileStream guard;
    private readonly int width, height, stride;
    private readonly bool bottomUp;
    private readonly double? dpiX, dpiY;

    private BmpNativeOutputSource(FileStream guard, int width, int height, bool bottomUp, int stride, double? dpiX, double? dpiY)
    { this.guard = guard; this.width = width; this.height = height; this.bottomUp = bottomUp; this.stride = stride; this.dpiX = dpiX; this.dpiY = dpiY; }

    /// <summary>Acquires an owned read guard and verifies the exact source hash before reading one bounded header.</summary>
    internal static BmpNativeOutputSource Open(NativeOutputSource source, byte[] buffer, CancellationToken token)
    {
        var guard = File.Open(source.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (guard.Length != source.ExpectedBytes || !StringComparer.OrdinalIgnoreCase.Equals(ClassicTiffOutputSource.Hash(guard, buffer, token), source.Sha256))
                throw new FileMetadataMismatchException();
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
            return new(guard, width, height, signedHeight > 0, stride, x == 0 ? null : x * 0.0254, y == 0 ? null : y * 0.0254);
        }
        catch { guard.Dispose(); throw; }
    }

    /// <summary>Rechecks previously inspected facts; storage row order is not a second EXIF rotation.</summary>
    internal void Confirm(NativeEditingPage page)
    {
        if (page.Raster != new NativeRasterPage(width, height, 1, dpiX, dpiY)) throw new FileMetadataMismatchException();
        page.Raster.Validate(page);
    }

    /// <summary>Fills a top-down BGR window; caller owns the bounded buffer and must not retain unfilled trailing bytes as pixels.</summary>
    internal void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token)
    {
        if (left < 0 || top < 0 || columns is < 1 or > 256 || rows is < 1 or > 256 || left + columns > width || top + rows > height ||
            target.Length < checked(columns * rows * 3)) throw new ArgumentException("Invalid BMP source window.");
        int rowBytes = columns * 3;
        for (int row = 0; row < rows; row++)
        {
            token.ThrowIfCancellationRequested(); int sourceY = bottomUp ? height - 1 - top - row : top + row;
            guard.Position = 54 + (long)sourceY * stride + left * 3L;
            guard.ReadExactly(target.AsSpan(row * rowBytes, rowBytes));
        }
    }

    /// <summary>Releases the conversion writer's source guard; no path deletion or archive mutation occurs.</summary>
    public void Dispose() => guard.Dispose();
}
