using DocView.Imaging.Contracts;
using DocView.Imaging.TiffCodec;
using System.Buffers.Binary;

namespace DocView.Imaging;

/// <summary>Bounds immutable TIFF directory indexes so page demand does not rescan every preceding directory.</summary>
/// <remarks>Eight indexes, at most 32768 offsets each. Native handles and source views remain request-owned.
/// Cached offsets are valid only for the exact anonymous snapshot generation, never for a path/timestamp.</remarks>
internal sealed class TiffPreviewDirectories
{
    private readonly Dictionary<Guid, (long[] Offsets, long Access)> entries = [];
    private long clock;
    internal int Select(Tiff file, SourceSnapshotReference source, Stream raw, int page, int expectedPages = 0)
    {
        if (!entries.TryGetValue(source.Generation, out var entry))
        {
            // Only follow IFD links: malformed tags on an unrequested page must not hide healthy pages.
            long[] offsets = ReadOffsets(raw, source.Bytes);
            if (entries.Count >= 8) entries.Remove(entries.MinBy(pair => pair.Value.Access).Key);
            entry = (offsets, ++clock); entries.Add(source.Generation, entry);
        }
        else entries[source.Generation] = (entry.Offsets, ++clock);
        // Publish validated structural count before rejecting a stale saved page index.
        if (expectedPages > 0 && expectedPages != entry.Offsets.Length)
            throw new FileMetadataMismatchException()
            { Diagnostic = new("SourceMetadata", "PageCountMismatch", Expected: expectedPages, Actual: entry.Offsets.Length) };
        if (page < 0 || page >= entry.Offsets.Length || !file.SetSubDirectory(entry.Offsets[page]))
            throw new ArgumentOutOfRangeException(nameof(page));
        return entry.Offsets.Length;
    }
    private static long[] ReadOffsets(Stream raw, long length)
    {
        Span<byte> header = stackalloc byte[8]; raw.Position = 0; raw.ReadExactly(header);
        bool little = header[0] == 'I' && header[1] == 'I';
        if (!little && !(header[0] == 'M' && header[1] == 'M')) throw new InvalidDataException("Invalid TIFF byte order.");
        ushort U16(ReadOnlySpan<byte> data) => little ? BinaryPrimitives.ReadUInt16LittleEndian(data) : BinaryPrimitives.ReadUInt16BigEndian(data);
        uint U32(ReadOnlySpan<byte> data) => little ? BinaryPrimitives.ReadUInt32LittleEndian(data) : BinaryPrimitives.ReadUInt32BigEndian(data);
        if (U16(header[2..]) != 42) throw new NotSupportedException("Classic TIFF directory index required.");
        long offset = U32(header[4..]); var offsets = new List<long>(); var seen = new HashSet<long>();
        Span<byte> buffer = stackalloc byte[4];
        while (offset != 0)
        {
            if (offsets.Count >= 32768) throw new NotSupportedException("TIFF page count exceeds the preview metadata budget.");
            if (offset < 8 || offset > length - 2 || !seen.Add(offset)) throw new InvalidDataException("Invalid TIFF directory chain.");
            raw.Position = offset; raw.ReadExactly(buffer[..2]);
            long next = offset + 2 + 12L * U16(buffer);
            if (next > length - 4) throw new InvalidDataException("Truncated TIFF directory chain.");
            offsets.Add(offset); raw.Position = next; raw.ReadExactly(buffer); offset = U32(buffer);
        }
        if (offsets.Count == 0) throw new InvalidDataException("TIFF has no readable directories.");
        return offsets.ToArray();
    }
}
