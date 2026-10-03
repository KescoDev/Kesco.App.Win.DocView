using BitMiracle.LibTiff.Classic;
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
    private sealed record Block(byte[] Bytes, int ValidBytes, long Access);
    private readonly Tiff file;
    private readonly int width, height, blockWidth, blockHeight, stride, across;
    private readonly bool tiled, msb;
    private readonly Dictionary<int, Block> cache = [];
    private int last = -1; private Block? lastBlock;
    private long bytes, clock;
    internal int Bits { get; }
    internal int Channels { get; }

    /// <summary>Checks source facts/representation/block bounds before any output creation or sample allocation.</summary>
    internal TiffNativeSamples(ClassicTiffOutputSource source, NativeEditingPage expected, ClassicTiffOutputSource.Directory directory)
    {
        file = Tiff.Open(source.Guard.Name, "r") ?? throw new InvalidDataException("Native TIFF samples cannot be opened.");
        try
        {
            if (!file.SetSubDirectory(source.DirectoryOffset(expected.SourcePageIndex))) throw new FileMetadataMismatchException();
            width = Value(TiffTag.IMAGEWIDTH); height = Value(TiffTag.IMAGELENGTH);
            int orientation = Value(TiffTag.ORIENTATION, true), unit = Value(TiffTag.RESOLUTIONUNIT, true);
            double? Resolution(TiffTag tag) => file.GetField(tag) is { } value ? value[0].ToDouble() : null;
            if (new NativeTiffPage(width, height, orientation, Resolution(TiffTag.XRESOLUTION), Resolution(TiffTag.YRESOLUTION), unit) != expected.Tiff)
                throw new FileMetadataMismatchException();
            Bits = Value(TiffTag.BITSPERSAMPLE, true); Channels = Value(TiffTag.SAMPLESPERPIXEL, true);
            int photo = Value(TiffTag.PHOTOMETRIC), format = Value(TiffTag.SAMPLEFORMAT, true), planes = Value(TiffTag.PLANARCONFIG, true);
            if (planes != 1 || format != 1 || Channels is < 1 or > 4 || Bits is not (1 or 2 or 4 or 8 or 16) ||
                !(photo is 0 or 1 or 3 && Channels == 1 || photo == 2 && Channels is 3 or 4 && Bits is 8 or 16))
                throw new UnsupportedDocumentFeaturesException();
            VerifyUniform(source, directory, 258, Bits); VerifyUniform(source, directory, 339, 1);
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
        catch { file.Dispose(); throw; }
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

    /// <summary>Copies one exact source sample group into a tile, restoring file endian or packed MSB order without colour conversion.</summary>
    internal void CopyPixel(int x, int y, Span<byte> destinationRow, int destinationX, bool outputLittle, CancellationToken token)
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
        int sourceRow = (y % blockHeight) * stride;
        if (Bits < 8)
        {
            int bit = (x % blockWidth) * Bits, offset = sourceRow + bit / 8;
            if (offset >= block.ValidBytes) throw new InvalidDataException("Truncated decoded TIFF samples.");
            int shift = msb ? 8 - Bits - bit % 8 : bit % 8;
            int value = block.Bytes[offset] >> shift & ((1 << Bits) - 1), targetBit = destinationX * Bits;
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
        int read = tiled ? file.ReadEncodedTile(key, data, 0, required) : file.ReadEncodedStrip(key, data, 0, required);
        token.ThrowIfCancellationRequested();
        if (read < required) throw new InvalidDataException("Native TIFF block decoding failed.");
        var block = new Block(data, read, 0); cache.Add(key, block); bytes += data.Length; return block;
    }

    /// <summary>Releases native codec resources and all per-page cached sample references; caller retains the sealed source guard.</summary>
    public void Dispose() { cache.Clear(); lastBlock = null; file.Dispose(); }
}
