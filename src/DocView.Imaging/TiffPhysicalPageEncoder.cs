using System.IO.Compression;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Worker-only sample-preserving TIFF geometry encoder, one 256×256 lossless Deflate tile at a time.</summary>
/// <remarks>Caller owns the exclusive bounded output and sealed source. The encoder owns one page decoder,
/// one tile buffer and one transient codec; it does not create a page/document MemoryStream. Coordinates
/// reverse editor orientation/crop and then source native TIFF orientation exactly once. New source precision,
/// sample representation, palette/alpha/ICC remain separate from an explicitly requested colour conversion.</remarks>
internal static class TiffPhysicalPageEncoder
{
    internal const int TileSize = 256;
    private const long MaximumPagePixels = 128000000;
    internal sealed record Chunks(uint[] Offsets, uint[] Bytes, int Width, int Height);

    /// <summary>Checks CPU/sample/source-orientation compatibility; the owning writer separately preflights all Wang geometry before output creation.</summary>
    internal static TiffSampleLayout Validate(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, NativeOutputPage page)
    {
        var size = Size(page);
        if ((long)size.Width * size.Height > MaximumPagePixels ||
            page.Page.Tiff!.Orientation != 1 &&
            page.Annotations != NativeAnnotationOutput.Remove && directory.Tags.Any(tag => tag.Number == 32932))
            throw new UnsupportedDocumentFeaturesException();
        using var samples = new TiffNativeSamples(source, page.Page, directory);
        if (page.Annotations == NativeAnnotationOutput.Burn)
        {
            samples.ValidateBurn(page.Color);
            return new(8, 3, 2, 1, 1);
        }
        if (!NativePixelColorConversion.IsMonochrome(page.Color)) return samples.Layout;
        samples.ValidateMonochrome();
        return new(page.Color == NativePixelColor.BlackWhite ? 1 : 8, 1, 1, 1, 1);
    }

    /// <summary>Writes only transformed output samples into bounded tiled compressed ranges; caller writes their TIFF directory.</summary>
    internal static Chunks Write(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, NativeOutputPage page,
        Stream output, long maximumBytes, CancellationToken token, TiffBurnAnnotations? annotations = null)
    {
        var size = Size(page); int across = (size.Width + TileSize - 1) / TileSize, down = (size.Height + TileSize - 1) / TileSize;
        if ((long)size.Width * size.Height > MaximumPagePixels) throw new UnsupportedDocumentFeaturesException();
        int count = checked(across * down); if (count > ClassicTiffOutputSource.MaximumChunks) throw new UnsupportedDocumentFeaturesException();
        var offsets = new uint[count]; var lengths = new uint[count];
        using var samples = new TiffNativeSamples(source, page.Page, directory);
        bool burn = page.Annotations == NativeAnnotationOutput.Burn;
        if (burn && annotations is null) throw new UnsupportedDocumentFeaturesException();
        if (burn) samples.ValidateBurn(page.Color);
        bool monochrome = NativePixelColorConversion.IsMonochrome(page.Color);
        if (monochrome) samples.ValidateMonochrome();
        int bits = burn ? 8 : monochrome ? page.Color == NativePixelColor.BlackWhite ? 1 : 8 : samples.Bits;
        int channels = burn ? 3 : monochrome ? 1 : samples.Channels;
        int stride = checked(TileSize * bits * channels / 8); var pixels = new byte[stride * TileSize];
        var frame = burn ? new PageFrame(1, TileSize, TileSize, new byte[TileSize * TileSize * 4], 0) : null;
        using var bounded = new LimitedStream(output, maximumBytes, token);
        for (int tile = 0; tile < count; tile++)
        {
            token.ThrowIfCancellationRequested(); Array.Clear(pixels); int left = tile % across * TileSize, top = tile / across * TileSize;
            int rows = Math.Min(TileSize, size.Height - top), columns = Math.Min(TileSize, size.Width - left);
            if (frame is not null)
            {
                Array.Clear(frame.Pixels);
                for (int offset = 3; offset < frame.Pixels.Length; offset += 4) frame.Pixels[offset] = 255;
            }
            for (int y = 0; y < rows; y++)
            {
                token.ThrowIfCancellationRequested(); var row = pixels.AsSpan(y * stride, stride);
                for (int x = 0; x < columns; x++)
                {
                    var raw = ToRawPixel(page, left + x, top + y);
                    if (frame is not null) samples.BurnPixel(raw.X, raw.Y, frame.Pixels.AsSpan((y * TileSize + x) * 4, 4), page.Color, token);
                    else if (!monochrome) samples.CopyPixel(raw.X, raw.Y, row, x, source.LittleEndian, token);
                    else
                    {
                        byte sample = samples.MonochromePixel(raw.X, raw.Y, page.Color, token);
                        if (bits == 8) row[x] = sample;
                        else if (sample != 0) row[x / 8] |= (byte)(1 << (7 - x % 8));
                    }
                }
            }
            if (frame is not null)
            {
                annotations!.DrawTile(frame, left, top, columns, rows, token);
                for (int y = 0; y < rows; y++)
                {
                    token.ThrowIfCancellationRequested();
                    for (int x = 0; x < columns; x++)
                    {
                        int sourceOffset = (y * TileSize + x) * 4, destination = y * stride + x * 3;
                        pixels[destination] = frame.Pixels[sourceOffset + 2]; pixels[destination + 1] = frame.Pixels[sourceOffset + 1];
                        pixels[destination + 2] = frame.Pixels[sourceOffset];
                    }
                }
            }
            if ((output.Position & 1) != 0) bounded.WriteByte(0);
            offsets[tile] = checked((uint)output.Position);
            using (var codec = new ZLibStream(bounded, CompressionLevel.Fastest, leaveOpen: true)) codec.Write(pixels);
            lengths[tile] = checked((uint)(output.Position - offsets[tile]));
        }
        return new(offsets, lengths, size.Width, size.Height);
    }

    /// <summary>Desired normalized stored page metadata; absent native resolution stays absent and transpose swaps axes only once.</summary>
    internal static NativeTiffPage OutputGeometry(NativeOutputPage page)
    {
        var size = Size(page); var original = page.Page.Tiff!;
        bool transpose = (original.Orientation >= 5) != ((page.QuarterTurns & 1) != 0);
        return new(size.Width, size.Height, 1, transpose ? original.YResolution : original.XResolution,
            transpose ? original.XResolution : original.YResolution, original.Unit);
    }

    /// <summary>Colour conversion requires decoding but does not authorize changing a separately retained Wang layer's coordinates.</summary>
    internal static bool NeedsEncoding(NativeOutputPage page) => GeometryChanged(page) || NativePixelColorConversion.IsMonochrome(page.Color) ||
        page.Annotations == NativeAnnotationOutput.Burn;

    /// <summary>True native spatial changes; unchanged source orientation by itself does not require rewriting compressed data.</summary>
    internal static bool GeometryChanged(NativeOutputPage page) => page.QuarterTurns != 0 || page.Crop.FlipX || page.Crop.FlipY ||
        page.Crop.X != 0 || page.Crop.Y != 0 || page.Crop.Width != page.Page.Width || page.Crop.Height != page.Page.Height;

    private static (int Width, int Height) Size(NativeOutputPage page) => (page.QuarterTurns & 1) == 0
        ? (checked((int)page.Crop.Width), checked((int)page.Crop.Height)) : (checked((int)page.Crop.Height), checked((int)page.Crop.Width));

    /// <summary>Integer centre mapping: inverse editor rotation/flips, crop offset, then inverse original TIFF orientation.</summary>
    private static (int X, int Y) ToRawPixel(NativeOutputPage page, int x, int y)
    {
        int w = (int)page.Crop.Width, h = (int)page.Crop.Height;
        (int X, int Y) normalized = page.QuarterTurns switch
        {
            0 => (x, y),
            1 => (y, h - 1 - x),
            2 => (w - 1 - x, h - 1 - y),
            3 => (w - 1 - y, x),
            _ => throw new ArgumentException("Invalid TIFF editor rotation.")
        };
        int nx = (int)page.Crop.X + (page.Crop.FlipX ? w - 1 - normalized.X : normalized.X);
        int ny = (int)page.Crop.Y + (page.Crop.FlipY ? h - 1 - normalized.Y : normalized.Y);
        var original = page.Page.Tiff!;
        return original.Orientation switch
        {
            1 => (nx, ny),
            2 => (original.RawWidth - 1 - nx, ny),
            3 => (original.RawWidth - 1 - nx, original.RawHeight - 1 - ny),
            4 => (nx, original.RawHeight - 1 - ny),
            5 => (ny, nx),
            6 => (ny, original.RawHeight - 1 - nx),
            7 => (original.RawWidth - 1 - ny, original.RawHeight - 1 - nx),
            8 => (original.RawWidth - 1 - ny, nx),
            _ => throw new FileMetadataMismatchException()
        };
    }

    /// <summary>Borrows the exclusive file without disposing it; codecs cannot exceed byte/cancellation bounds, including final flush.</summary>
    private sealed class LimitedStream(Stream output, long maximum, CancellationToken token) : Stream
    {
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => output.Length;
        public override long Position { get => output.Position; set => throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        { token.ThrowIfCancellationRequested(); if (output.Position > maximum - buffer.Length) throw new UnsupportedDocumentFeaturesException(); output.Write(buffer); }
        public override void WriteByte(byte value) { Span<byte> one = stackalloc byte[1]; one[0] = value; Write(one); }
        public override void Flush() { token.ThrowIfCancellationRequested(); output.Flush(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
