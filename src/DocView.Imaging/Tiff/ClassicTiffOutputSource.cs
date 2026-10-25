using System.Buffers.Binary;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Worker-owned sealed classic-TIFF reader for bounded raw chunk/metadata copying, never full-page decoding.</summary>
/// <remarks>The TIFF writer owns/disposes this read guard. Indexing walks only directory headers once; a selected
/// directory retains at most 4096 small tag descriptors. Native pointers, unknown offset graphs and old JPEG are
/// explicitly unsupported for rewriting. Whole-source passthrough does not interpret/drop their payloads.
/// No filename/link metadata is opened; borrowed metadata/chunk offsets must remain inside this sealed file.</remarks>
internal sealed partial class ClassicTiffOutputSource : IDisposable
{
    internal const int MaximumEntries = 4096, MaximumChunks = 1000000;
    internal const long MaximumValueBytes = 16 * 1024 * 1024, MaximumMetadataBytes = 32 * 1024 * 1024;
    private static readonly HashSet<ushort> SelfContainedTags =
    [
        254,255,256,257,258,259,262,263,264,265,266,269,270,271,272,273,274,277,278,279,280,281,282,283,284,
        285,286,287,290,291,292,293,296,297,301,305,306,315,316,317,318,319,320,321,322,323,324,325,326,327,
        332,333,334,336,337,338,339,340,341,342,343,344,345,347,529,530,531,532,700,32932,34675,40091,40092,40093,40094,40095
    ];
    internal sealed record Tag(ushort Number, ushort Type, uint Count, long Position, long Bytes);
    internal sealed record Directory(Tag[] Tags, uint[] ChunkOffsets, uint[] ChunkBytes, ushort OffsetsTag);
    internal FileStream Guard { get; }
    internal bool LittleEndian { get; }
    private readonly uint[] directories;
    /// <summary>Direct validated native directory offset; avoids rescanning a many-page chain for each sample decoder.</summary>
    internal long DirectoryOffset(int page) => (uint)page < directories.Length ? directories[page] : throw new ArgumentOutOfRangeException(nameof(page));

    private ClassicTiffOutputSource(FileStream guard, bool littleEndian, uint[] directories)
    { Guard = guard; LittleEndian = littleEndian; this.directories = directories; }

    /// <summary>Owns a read guard only after hash, classic header, bounded/cycle-free chain and expected count agree.</summary>
    internal static ClassicTiffOutputSource Open(NativeOutputSource facts, byte[] buffer, CancellationToken token)
    {
        var guard = File.Open(facts.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            if (guard.Length != facts.ExpectedBytes || !Hash(guard, buffer, token).Equals(facts.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new FileMetadataMismatchException();
            Span<byte> header = stackalloc byte[8]; guard.Position = 0; guard.ReadExactly(header);
            bool little = header[0] == 'I' && header[1] == 'I';
            if (!little && !(header[0] == 'M' && header[1] == 'M') || U16(header[2..], little) != 42)
                throw new UnsupportedDocumentFeaturesException();
            uint current = U32(header[4..], little); var seen = new HashSet<uint>(); var offsets = new List<uint>();
            Span<byte> record = stackalloc byte[4];
            while (current != 0)
            {
                token.ThrowIfCancellationRequested();
                if (offsets.Count >= short.MaxValue || current < 8 || !seen.Add(current)) throw new UnsupportedDocumentFeaturesException();
                ReadAt(guard, current, record[..2]); int count = U16(record, little);
                if (count is < 1 or > MaximumEntries) throw new UnsupportedDocumentFeaturesException();
                long next = (long)current + 2 + count * 12L;
                ReadAt(guard, next, record); offsets.Add(current); current = U32(record, little);
            }
            if (offsets.Count != facts.ExpectedPages) throw new FileMetadataMismatchException();
            return new(guard, little, offsets.ToArray());
        }
        catch { guard.Dispose(); throw; }
    }

    /// <summary>Reads only known self-contained selected-page tags and bounded compressed chunk identities.</summary>
    internal Directory ReadDirectory(int page, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if ((uint)page >= directories.Length) throw new ArgumentOutOfRangeException(nameof(page));
        long start = directories[page]; Span<byte> record = stackalloc byte[12]; ReadAt(Guard, start, record[..2]);
        int count = U16(record, LittleEndian); var tags = new Tag[count]; var numbers = new HashSet<ushort>(); long metadata = 0;
        for (int index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested(); long position = start + 2 + index * 12L; ReadAt(Guard, position, record);
            ushort number = U16(record, LittleEndian), type = U16(record[2..], LittleEndian); uint items = U32(record[4..], LittleEndian);
            ValidateYCbCrTagShape(number, type, items);
            int size = type switch { 1 or 2 or 6 or 7 => 1, 3 or 8 => 2, 4 or 9 or 11 => 4, 5 or 10 or 12 => 8, _ => 0 };
            long bytes = (long)items * size;
            if (!numbers.Add(number) || !SelfContainedTags.Contains(number) || size == 0 || bytes > MaximumValueBytes ||
                (metadata += bytes) > MaximumMetadataBytes) throw new UnsupportedDocumentFeaturesException();
            long value = bytes <= 4 ? position + 8 : U32(record[8..], LittleEndian);
            if (value < 8 || value > Guard.Length - bytes) throw new InvalidDataException("Invalid TIFF value range.");
            if (number == 32932 && type is not (1 or 7)) throw new UnsupportedDocumentFeaturesException();
            tags[index] = new(number, type, items, value, bytes);
        }
        uint Scalar(ushort number, uint? fallback = null)
        {
            var tag = tags.FirstOrDefault(value => value.Number == number);
            if (tag is null) return fallback ?? throw new InvalidDataException("Missing TIFF geometry tag.");
            if (tag.Count != 1 || tag.Type is not (3 or 4)) throw new UnsupportedDocumentFeaturesException();
            Span<byte> scalar = stackalloc byte[4]; ReadAt(Guard, tag.Position, scalar[..(tag.Type == 3 ? 2 : 4)]);
            return tag.Type == 3 ? U16(scalar, LittleEndian) : U32(scalar, LittleEndian);
        }
        if (Scalar(259, 1) == 6) throw new UnsupportedDocumentFeaturesException();
        uint width = Scalar(256), height = Scalar(257), planes = Scalar(284, 1), samples = Scalar(277, 1);
        if (width is < 1 or > 200000 || height is < 1 or > 200000 || planes is < 1 or > 2 || samples is < 1 or > 64)
            throw new UnsupportedDocumentFeaturesException();
        ValidateYCbCrMetadata(tags, width, height, samples, planes, Scalar(259, 1), Scalar(262, 0), Scalar(274, 1), token);
        if (Scalar(262, 0) == 3)
        {
            uint bits = Scalar(258, 1);
            var colorMap = tags.SingleOrDefault(tag => tag.Number == 320);
            // A palette index has no defined color without all three SHORT lookup tables.
            // Validate the selected directory before any rewritten output is created; opaque whole-file copying is separate.
            if (bits is < 1 or > 16 || colorMap is null || colorMap.Type != 3 || colorMap.Count != 3u * (1u << (int)bits))
                throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples);
        }
        bool tiled = numbers.Contains(324) || numbers.Contains(325);
        if (tiled && (numbers.Contains(273) || numbers.Contains(279))) throw new UnsupportedDocumentFeaturesException();
        ushort offsetsTag = (ushort)(tiled ? 324 : 273), bytesTag = (ushort)(tiled ? 325 : 279);
        var offsets = Values(tags.SingleOrDefault(value => value.Number == offsetsTag), token);
        var sizes = Values(tags.SingleOrDefault(value => value.Number == bytesTag), token);
        if (offsets.Length != sizes.Length) throw new InvalidDataException("Inconsistent TIFF chunk tables.");
        long expected;
        if (tiled)
        {
            uint tileWidth = Scalar(322), tileHeight = Scalar(323);
            if (tileWidth == 0 || tileHeight == 0) throw new InvalidDataException("Invalid TIFF tile geometry.");
            expected = ((width + (long)tileWidth - 1) / tileWidth) * ((height + (long)tileHeight - 1) / tileHeight);
        }
        else
        {
            uint rows = Scalar(278, uint.MaxValue);
            if (rows == 0) throw new InvalidDataException("Invalid TIFF strip geometry.");
            expected = (height + (long)rows - 1) / rows;
        }
        if (planes == 2) expected *= samples;
        if (expected != offsets.Length) throw new UnsupportedDocumentFeaturesException();
        for (int index = 0; index < offsets.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            if (offsets[index] < 8 || sizes[index] == 0 || offsets[index] > Guard.Length - sizes[index])
                throw new InvalidDataException("Invalid TIFF chunk range.");
        }
        var directory = new Directory(tags, offsets, sizes, offsetsTag);
        if (Scalar(262, 0) == 6 && Scalar(259, 1) == 1)
            ValidateUncompressedYCbCrChunks(directory, width, height, Scalar(278, uint.MaxValue),
                tiled ? Scalar(322) : 0, tiled ? Scalar(323) : 0, token);
        return directory;
    }

    /// <summary>Reads at most two bounded primitive chunk arrays per selected page; no chunk's compressed bytes are allocated here.</summary>
    private uint[] Values(Tag? tag, CancellationToken token)
    {
        if (tag is null || tag.Count is < 1 or > MaximumChunks || tag.Type is not (3 or 4)) throw new UnsupportedDocumentFeaturesException();
        int size = tag.Type == 3 ? 2 : 4; var bytes = new byte[checked((int)tag.Count * size)]; ReadAt(Guard, tag.Position, bytes);
        var values = new uint[tag.Count];
        for (int index = 0; index < values.Length; index++)
        {
            if ((index & 255) == 0) token.ThrowIfCancellationRequested();
            var value = bytes.AsSpan(index * size, size); values[index] = size == 2 ? U16(value, LittleEndian) : U32(value, LittleEndian);
        }
        return values;
    }

    /// <summary>Hashes a borrowed stream through one reusable caller buffer; resets its position and returns only private integrity evidence.</summary>
    internal static string Hash(Stream input, byte[] buffer, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); input.Position = 0;
        while (true) { token.ThrowIfCancellationRequested(); int count = input.Read(buffer); if (count == 0) break; hash.AppendData(buffer, 0, count); }
        token.ThrowIfCancellationRequested(); return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Every borrowed file range is widened/bounds-checked before a seek/read; no external linked resource may be followed.</summary>
    internal static void ReadAt(Stream input, long offset, Span<byte> bytes)
    { if (offset < 0 || offset > input.Length - bytes.Length) throw new InvalidDataException("Invalid TIFF record range."); input.Position = offset; input.ReadExactly(bytes); }
    internal static ushort U16(ReadOnlySpan<byte> value, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(value) : BinaryPrimitives.ReadUInt16BigEndian(value);
    internal static uint U32(ReadOnlySpan<byte> value, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(value) : BinaryPrimitives.ReadUInt32BigEndian(value);
    /// <summary>Releases only this reader's sealed source guard; source files are never deleted or modified.</summary>
    public void Dispose() => Guard.Dispose();
}
