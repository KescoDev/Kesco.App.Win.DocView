using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Worker-owned native unsigned TIFF samples for lossless physical editing, without an RGBA conversion.</summary>
/// <remarks>One page, direct validated IFD seek, contig gray/palette/RGB(A); no linked resources are opened.
/// Decoder blocks at most 32 MiB, LRU at most 64 MiB/128 entries, recycled buffers where size agrees. Tiff owns
/// its native/codec state, this object owns all decoded arrays and releases them at page completion. No full
/// document pixels/history are retained. 16-bit samples are native host byte order, per LibTiff decode contract.</remarks>
internal sealed class TiffNativeSamples : IDisposable
{
    private const long MaximumBlockBytes = 32 * 1024 * 1024, MaximumCacheBytes = 64 * 1024 * 1024;
    private const int MaximumBlocks = 128;
    private sealed record Block(byte[] Bytes, int ValidBytes, long Access, bool Missing = false);
    private readonly bool recoverMissingPreviewBlocks;
    internal bool HasMissingRasterBlocks { get; private set; }
    private readonly Tiff file;
    private readonly int width, height, blockWidth, blockHeight, stride, across;
    private readonly bool tiled, msb, ownsFile;
    private readonly Dictionary<int, Block> cache = [];
    private int last = -1; private Block? lastBlock;
    private long bytes, clock;
    private uint[]? palette;
    private bool colorValidated;
    internal TiffSampleLayout Layout { get; }
    internal int Bits { get; }
    internal int Channels { get; }

    /// <summary>Checks source facts/representation/block bounds before any output creation or sample allocation.</summary>
    internal TiffNativeSamples(ClassicTiffOutputSource source, NativeEditingPage expected, ClassicTiffOutputSource.Directory directory,
        bool allowVerifiedGrayJpeg = false, CancellationToken token = default)
        : this(OpenSource(source, expected, directory, allowVerifiedGrayJpeg, token), ownsFile: true)
    {
        try { VerifyUniform(source, directory, 258, Bits); VerifyUniform(source, directory, 339, 1); }
        catch { Dispose(); throw; }
    }

    /// <summary>Borrows the selected read-only preview directory; caller retains and disposes its TIFF after this cache is released.</summary>
    internal static TiffNativeSamples BorrowForMonochrome(Tiff file)
    {
        var samples = new TiffNativeSamples(file, ownsFile: false, recoverMissingPreviewBlocks: true);
        try { samples.ValidateMonochrome(); return samples; }
        catch { samples.Dispose(); throw; }
    }

    /// <summary>Actual unsigned packed/Gray8 samples eligible for coverage display, without colour-management loss.</summary>
    internal static TiffNativeSamples? BorrowForCoverage(Tiff file, bool allowRgb = false)
    {
        var layout = TiffSampleLayout.Read(file);
        bool gray = layout.Bits is 1 or 8 && layout.Channels == 1 && layout.Photometric is 0 or 1;
        bool rgb = allowRgb && layout.Bits == 8 && layout.Channels == 3 && layout.Photometric == 2;
        if ((!gray && !rgb) ||
            layout.SampleFormat != 1 || layout.Planes != 1 || file.GetField(TiffTag.EXTRASAMPLES) is not null ||
            new[] { 290, 291, 301, 318, 319, 342, 34675 }.Any(tag => file.GetField((TiffTag)tag) is not null)) return null;
        try { return new TiffNativeSamples(file, ownsFile: false, recoverMissingPreviewBlocks: true); }
        catch (NotSupportedException) when (rgb) { return null; } // Retain the existing RGBA block capability/budget.
    }

    /// <summary>Visits each touched raw block once in source order; borrowed bytes live only during the callback.</summary>
    internal void VisitBlocks(int x, int y, int w, int h, Action<byte[], int, int, int, int, int, int, bool, bool> visit,
        CancellationToken token)
    {
        if (x < 0 || y < 0 || w < 1 || h < 1 || (long)x + w > width || (long)y + h > height)
            throw new ArgumentOutOfRangeException(nameof(x));
        for (int by = y / blockHeight; by <= (y + h - 1) / blockHeight; by++)
            for (int bx = x / blockWidth; bx <= (x + w - 1) / blockWidth; bx++)
            {
                token.ThrowIfCancellationRequested();
                var block = Decode(by * across + bx, token);
                visit(block.Bytes, bx * blockWidth, by * blockHeight, Math.Min(blockWidth, width - bx * blockWidth),
                    Math.Min(blockHeight, height - by * blockHeight), stride, Bits, msb, Layout.Photometric == 0);
                // Coverage is sequential, not random access: do not retain an already consumed block band.
                cache.Clear(); bytes = 0; last = -1; lastBlock = null;
            }
    }

    /// <summary>Owns source selection/fact checking; failure closes the native reader without touching the sealed caller guard.</summary>
    private static Tiff OpenSource(ClassicTiffOutputSource source, NativeEditingPage expected, ClassicTiffOutputSource.Directory directory,
        bool allowVerifiedGrayJpeg, CancellationToken token)
    {
        var file = Tiff.Open(source.Guard.Name, "r") ?? throw new InvalidDataException("Native TIFF samples cannot be opened.");
        try
        {
            if (!file.SetSubDirectory(source.DirectoryOffset(expected.SourcePageIndex))) throw new FileMetadataMismatchException();
            int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
            int orientation = file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt(), unit = file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt();
            if (new NativeTiffPage(width, height, orientation, TiffDensity.Read(file, TiffTag.XRESOLUTION), TiffDensity.Read(file, TiffTag.YRESOLUTION), unit) != expected.Tiff)
                throw new FileMetadataMismatchException();
            if (allowVerifiedGrayJpeg && TiffGrayJpegCompatibility.IsMislabeled(source,directory))
                TiffGrayJpegCompatibility.Normalize(file,source,directory,expected,token);
            return file;
        }
        catch { file.Dispose(); throw; }
    }

    private TiffNativeSamples(Tiff file, bool ownsFile, bool recoverMissingPreviewBlocks = false)
    {
        this.file = file; this.ownsFile = ownsFile; this.recoverMissingPreviewBlocks = recoverMissingPreviewBlocks;
        try
        {
            width = Value(TiffTag.IMAGEWIDTH); height = Value(TiffTag.IMAGELENGTH);
            Layout = TiffSampleLayout.Read(file); Bits = Layout.Bits; Channels = Layout.Channels;
            if (width is < 1 or > 200000 || height is < 1 or > 200000 ||
                Layout.Planes != 1 || Layout.SampleFormat != 1 || Channels is < 1 or > 4 || Bits is not (1 or 2 or 4 or 8 or 16) ||
                !(Layout.Photometric is 0 or 1 or 3 && Channels == 1 || Layout.Photometric == 2 && Channels is 3 or 4 && Bits is 8 or 16))
                throw new UnsupportedDocumentFeaturesException();
            tiled = file.IsTiled(); msb = file.IsMSB2LSB();
            blockWidth = tiled ? Value(TiffTag.TILEWIDTH) : width;
            blockHeight = tiled ? Value(TiffTag.TILELENGTH) : Value(TiffTag.ROWSPERSTRIP, true);
            if (blockHeight == -1 || !tiled && blockHeight > height) blockHeight = height;
            stride = tiled ? file.TileRowSize() : file.ScanlineSize();
            if (blockWidth <= 0 || blockHeight <= 0) throw new UnsupportedDocumentFeaturesException();
            across = tiled ? checked((int)((width + (long)blockWidth - 1) / blockWidth)) : 1;
            if (blockWidth <= 0 || blockHeight <= 0 || stride <= 0 || stride != ((long)blockWidth * Bits * Channels + 7) / 8 ||
                (long)stride * blockHeight > MaximumBlockBytes) throw new UnsupportedDocumentFeaturesException();
        }
        catch { if (ownsFile) file.Dispose(); throw; }
    }

    private int Value(TiffTag tag, bool defaulted = false) => (defaulted ? file.GetFieldDefaulted(tag) : file.GetField(tag))?[0].ToInt()
        ?? throw new UnsupportedDocumentFeaturesException();

    /// <summary>Rejects differing per-channel precision/sample-format that cannot be represented by this lossless contig contract.</summary>
    private void VerifyUniform(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, ushort number, int expected)
    {
        var tag = directory.Tags.FirstOrDefault(value => value.Number == number); if (tag is null) return;
        if (tag.Type != 3 || tag.Count != 1 && tag.Count != Channels) throw new UnsupportedDocumentFeaturesException();
        Span<byte> sample = stackalloc byte[2];
        for (int index = 0; index < tag.Count; index++)
        {
            ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position + index * 2, sample);
            if (ClassicTiffOutputSource.U16(sample, source.LittleEndian) != expected) throw new UnsupportedDocumentFeaturesException();
        }
    }

    /// <summary>Rejects PDF source-row access whose touched block band cannot remain resident in the bounded page cache.</summary>
    /// <remarks>Called after source geometry/profile confirmation and before decoding. Transposed rows touch
    /// source block rows; ordinary tiled rows touch source tile columns. Resident bands avoid repeated large
    /// decompression on subsequent PDF rows without expanding the cache or allocating a full source bitmap.</remarks>
    internal void ValidatePdfRowWorkingBand(NativeEditingPage page, PageRenderRegion crop)
    {
        var original = page.Tiff ?? throw new ArgumentException("Missing TIFF source geometry.");
        crop.ValidateWithin(page.Width, page.Height, integralPixels: true);
        var first = NativePixelGeometry.ToRawTiffSource(original, checked((int)crop.X), checked((int)crop.Y));
        var last = NativePixelGeometry.ToRawTiffSource(original, checked((int)(crop.X + crop.Width - 1)), checked((int)(crop.Y + crop.Height - 1)));
        int minimumX = Math.Min(first.X, last.X), maximumX = Math.Max(first.X, last.X);
        int minimumY = Math.Min(first.Y, last.Y), maximumY = Math.Max(first.Y, last.Y);
        if (minimumX < 0 || minimumY < 0 || maximumX >= width || maximumY >= height) throw new FileMetadataMismatchException();
        bool transpose = original.Orientation >= 5;
        long requiredBlocks = transpose ? maximumY / blockHeight - minimumY / blockHeight + 1L :
            tiled ? maximumX / blockWidth - minimumX / blockWidth + 1L : 1;
        if (requiredBlocks > MaximumBlocks) throw new UnsupportedDocumentFeaturesException();
        long requiredBytes;
        if (tiled) requiredBytes = requiredBlocks * stride * blockHeight;
        else if (!transpose) requiredBytes = (long)stride * blockHeight;
        else
        {
            int begin = minimumY / blockHeight, end = maximumY / blockHeight;
            requiredBytes = 0;
            for (int index = begin; index <= end; index++) requiredBytes += (long)stride * Math.Min(blockHeight, height - index * blockHeight);
        }
        if (requiredBytes > MaximumCacheBytes) throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Copies one exact source sample group into a tile, restoring file endian or packed MSB order without colour conversion.</summary>
    internal void CopyPixel(int x, int y, Span<byte> destinationRow, int destinationX, bool outputLittle, CancellationToken token)
    {
        var block = PixelBlock(x, y, token);
        int sourceRow = (y % blockHeight) * stride;
        if (Bits < 8)
        {
            int value = PackedSample(block, sourceRow, x), targetBit = destinationX * Bits;
            destinationRow[targetBit / 8] |= (byte)(value << (8 - Bits - targetBit % 8));
        }
        else
        {
            int group = Bits / 8 * Channels, offset = sourceRow + (x % blockWidth) * group;
            if (offset > block.ValidBytes - group) throw new InvalidDataException("Truncated decoded TIFF samples.");
            var destination = destinationRow.Slice(destinationX * group, group); block.Bytes.AsSpan(offset, group).CopyTo(destination);
            if (Bits == 16 && outputLittle != BitConverter.IsLittleEndian)
                for (int index = 0; index < group; index += 2) (destination[index], destination[index + 1]) = (destination[index + 1], destination[index]);
        }
    }

    /// <summary>Admits raw-sample luminance only when it cannot discard transparency or misrepresent explicit colour management.</summary>
    internal void ValidateMonochrome()
    {
        if (colorValidated) return;
        if (Channels is not (1 or 3) || file.GetField(TiffTag.EXTRASAMPLES) is not null ||
            new[] { 290, 291, 301, 318, 319, 342, 34675 }.Any(tag => file.GetField((TiffTag)tag) is not null))
            throw new UnsupportedDocumentFeaturesException();
        if (Layout.Photometric == 3)
        {
            var map = file.GetField(TiffTag.COLORMAP); int count = 1 << Bits;
            if (map is null || map.Length < 3) throw new UnsupportedDocumentFeaturesException();
            var red = map[0].ToUShortArray(); var green = map[1].ToUShortArray(); var blue = map[2].ToUShortArray();
            if (red is null || green is null || blue is null || red.Length != count || green.Length != count || blue.Length != count)
                throw new UnsupportedDocumentFeaturesException();
            // Same historical all-eight-bit palette recognition as LibTiff's RGBA path; do not scale one channel independently.
            bool eightBit = !red.Any(value => value > 255) && !green.Any(value => value > 255) && !blue.Any(value => value > 255);
            int shift = eightBit ? 0 : 8; palette = new uint[count];
            for (int index = 0; index < count; index++) palette[index] =
                (uint)((red[index] >> shift) | (green[index] >> shift) << 8 | (blue[index] >> shift) << 16);
        }
        colorValidated = true;
    }

    /// <summary>Converts one original raw sample before any spatial display resampling; no full-page RGB intermediate.</summary>
    internal byte MonochromePixel(int x, int y, NativePixelColor color, CancellationToken token)
    {
        uint rgb = ColorPixel(x, y, token);
        return NativePixelColorConversion.Convert((byte)rgb, (byte)(rgb >> 8), (byte)(rgb >> 16), color);
    }

    /// <summary>Admits RGB8 Burn only when source samples can be represented exactly; explicit Gray/BW owns its separate precision reduction.</summary>
    internal void ValidateBurn(NativePixelColor color)
    {
        ValidateMonochrome();
        if (NativePixelColorConversion.IsMonochrome(color)) return;
        if (Bits == 16) throw new UnsupportedDocumentFeaturesException();
        if (Layout.Photometric != 3) return;
        var map = file.GetField(TiffTag.COLORMAP)!;
        var channels = map.Take(3).Select(value => value.ToUShortArray()).ToArray();
        bool historicalEightBit = channels.All(channel => channel.All(value => value <= 255));
        if (!historicalEightBit && channels.Any(channel => channel.Any(value => value % 257 != 0)))
            throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Writes one admitted opaque base pixel; monochrome conversion precedes overlay drawing as in the source workflow.</summary>
    internal void BurnPixel(int x, int y, Span<byte> bgra, NativePixelColor color, CancellationToken token)
    {
        uint rgb = ColorPixel(x, y, token);
        byte red = (byte)rgb, green = (byte)(rgb >> 8), blue = (byte)(rgb >> 16);
        if (NativePixelColorConversion.IsMonochrome(color)) red = green = blue = NativePixelColorConversion.Convert(red, green, blue, color);
        bgra[0] = blue; bgra[1] = green; bgra[2] = red; bgra[3] = 255;
    }

    /// <summary>Reads an admitted RGB8 sample from the shared block cache; callers decide whether precision reduction is authorized.</summary>
    private uint ColorPixel(int x, int y, CancellationToken token)
    {
        if (!colorValidated) throw new InvalidOperationException("Monochrome samples were not admitted.");
        var block = PixelBlock(x, y, token); int row = (y % blockHeight) * stride;
        if (block.Missing) return 0xffffff;
        int offset = row + (x % blockWidth) * Bits / 8 * Channels;
        byte red, green, blue;
        if (Layout.Photometric == 3)
        {
            int index;
            if (Bits < 8) index = PackedSample(block, row, x);
            else
            {
                if (offset > block.ValidBytes - Bits / 8) throw new InvalidDataException("Truncated decoded TIFF samples.");
                index = Bits == 8 ? block.Bytes[offset] : BitConverter.ToUInt16(block.Bytes, offset);
            }
            uint rgb = palette![index]; red = (byte)rgb; green = (byte)(rgb >> 8); blue = (byte)(rgb >> 16);
        }
        else if (Layout.Photometric == 2)
        {
            int unit = Bits / 8, high = Bits == 16 && BitConverter.IsLittleEndian ? 1 : 0;
            if (offset > block.ValidBytes - 3 * unit) throw new InvalidDataException("Truncated decoded TIFF samples.");
            red = block.Bytes[offset + high]; green = block.Bytes[offset + unit + high]; blue = block.Bytes[offset + 2 * unit + high];
        }
        else
        {
            byte gray;
            if (Bits < 8) gray = (byte)(PackedSample(block, row, x) * 255 / ((1 << Bits) - 1));
            else
            {
                if (offset > block.ValidBytes - Bits / 8) throw new InvalidDataException("Truncated decoded TIFF samples.");
                gray = block.Bytes[offset + (Bits == 16 && BitConverter.IsLittleEndian ? 1 : 0)];
            }
            red = green = blue = Layout.Photometric == 0 ? (byte)(255 - gray) : gray;
        }
        return (uint)(red | green << 8 | blue << 16);
    }

    private int PackedSample(Block block, int row, int x)
    {
        int bit = (x % blockWidth) * Bits, offset = row + bit / 8;
        if (offset >= block.ValidBytes) throw new InvalidDataException("Truncated decoded TIFF samples.");
        return block.Bytes[offset] >> (msb ? 8 - Bits - bit % 8 : bit % 8) & ((1 << Bits) - 1);
    }

    /// <summary>Shares one admitted block cache between exact-copy and explicit monochrome conversion paths.</summary>
    private Block PixelBlock(int x, int y, CancellationToken token)
    {
        if ((uint)x >= width || (uint)y >= height) throw new FileMetadataMismatchException();
        int key = (y / blockHeight) * across + x / blockWidth;
        Block block;
        if (last == key) block = lastBlock!;
        else
        {
            if (!cache.TryGetValue(key, out block!)) block = Decode(key, token);
            block = block with { Access = ++clock }; cache[key] = block; last = key; lastBlock = block;
        }
        return block;
    }

    /// <summary>Owns one bounded decoded block through LRU eviction; failures never publish partially decoded stale buffers.</summary>
    private Block Decode(int key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); int by = key / across;
        int rows = tiled ? blockHeight : Math.Min(blockHeight, height - by * blockHeight);
        int required = checked(rows * stride); byte[]? recycled = null;
        while (cache.Count >= MaximumBlocks || bytes + required > MaximumCacheBytes)
        {
            var oldest = cache.MinBy(value => value.Value.Access); cache.Remove(oldest.Key); bytes -= oldest.Value.Bytes.Length;
            if (oldest.Key == last) { last = -1; lastBlock = null; }
            if (oldest.Value.Bytes.Length == required) recycled = oldest.Value.Bytes;
        }
        var data = recycled ?? new byte[required];
        bool missing = recoverMissingPreviewBlocks && file.IsMissingRasterBlock(key);
        int read;
        if (missing)
        {
            // Only preview borrows opt into this path. Native output/physical edits still decode strictly.
            Array.Fill(data, Layout.Photometric == 0 ? (byte)0 : (byte)255);
            HasMissingRasterBlocks = true; read = required;
        }
        else read = tiled ? file.ReadEncodedTile(key, data, 0, required) : file.ReadEncodedStrip(key, data, 0, required);
        token.ThrowIfCancellationRequested();
        if (read < required) throw new InvalidDataException("Native TIFF block decoding failed.");
        var block = new Block(data, read, 0, missing); cache.Add(key, block); bytes += data.Length; return block;
    }

    /// <summary>Releases native codec resources and all per-page cached sample references; caller retains the sealed source guard.</summary>
    public void Dispose() { cache.Clear(); lastBlock = null; palette = null; if (ownsFile) file.Dispose(); }
}
