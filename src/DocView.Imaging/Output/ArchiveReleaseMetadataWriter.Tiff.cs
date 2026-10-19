using System.Buffers.Binary;
using System.Text;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

public static partial class ArchiveReleaseMetadataWriter
{
    /// <summary>Добавляет ограниченные заменяющие IFD, сохраняя исходные записи, кроме описания, и все смещения полос и плиток.</summary>
    /// <remarks>The caller's private file alone is writable. Old IFDs remain inert; header is changed after the complete
    /// chain is written. Each page uses one at-most-512-entry buffer. Classic TIFF II/MM only; cycles and page mismatch
    /// refuse. Replaces the description exactly as legacy SetMarkToTif; Wang/custom tags are never parsed/re-encoded.</remarks>
    private static void WriteTiff(NativeOutputPlan plan, PreparedNativeOutput prepared, string mark, CancellationToken token)
    {
        using (var file = File.Open(plan.OutputPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Span<byte> header = stackalloc byte[8]; file.ReadExactly(header);
            bool little = header[0] == 'I' && header[1] == 'I';
            if (!little && !(header[0] == 'M' && header[1] == 'M')) throw new UnsupportedDocumentFeaturesException();
            ushort U16(ReadOnlySpan<byte> b) => little ? BinaryPrimitives.ReadUInt16LittleEndian(b) : BinaryPrimitives.ReadUInt16BigEndian(b);
            uint U32(ReadOnlySpan<byte> b) => little ? BinaryPrimitives.ReadUInt32LittleEndian(b) : BinaryPrimitives.ReadUInt32BigEndian(b);
            void W16(Span<byte> b, ushort value) { if (little) BinaryPrimitives.WriteUInt16LittleEndian(b, value); else BinaryPrimitives.WriteUInt16BigEndian(b, value); }
            void W32(Span<byte> b, uint value) { if (little) BinaryPrimitives.WriteUInt32LittleEndian(b, value); else BinaryPrimitives.WriteUInt32BigEndian(b, value); }
            if (U16(header[2..]) != 42) throw new UnsupportedDocumentFeaturesException();
            long originalBytes = file.Length; uint directory = U32(header[4..]); var seen = new HashSet<uint>();
            byte[] text = Encoding.ASCII.GetBytes(mark + "\0");
            if (file.Length + text.Length + 1 > plan.MaximumBytes) throw new UnsupportedDocumentFeaturesException();
            file.Position = file.Length; if ((file.Position & 1) != 0) file.WriteByte(0);
            uint textOffset = checked((uint)file.Position); file.Write(text);
            uint first = 0; long priorLink = 0; Span<byte> scalar = stackalloc byte[4];
            for (int page = 0; page < prepared.PageCount; page++)
            {
                token.ThrowIfCancellationRequested();
                if (directory < 8 || directory > originalBytes - 2 || !seen.Add(directory)) throw new FileMetadataMismatchException();
                file.Position = directory; file.ReadExactly(scalar[..2]); int count = U16(scalar);
                if (count is < 1 or > 512 || directory + 2L + 12L * count + 4 > originalBytes) throw new UnsupportedDocumentFeaturesException();
                byte[] entries = new byte[count * 12]; file.ReadExactly(entries); file.ReadExactly(scalar); uint next = U32(scalar);
                var values = new SortedDictionary<ushort, byte[]>();
                for (int index = 0; index < count; index++)
                {
                    var entry = entries.AsSpan(index * 12, 12); ushort tag = U16(entry);
                    if (!values.TryAdd(tag, entry.ToArray())) throw new FileMetadataMismatchException();
                }
                var description = new byte[12]; W16(description, 270); W16(description.AsSpan(2), 2);
                W32(description.AsSpan(4), checked((uint)text.Length)); W32(description.AsSpan(8), textOffset); values[270] = description;
                long append = (file.Length + 1) & ~1L;
                if (append + 2 + 12L * values.Count + 4 > plan.MaximumBytes) throw new UnsupportedDocumentFeaturesException();
                file.Position = file.Length; if (file.Position != append) file.WriteByte(0);
                uint current = checked((uint)file.Position); if (first == 0) first = current;
                W16(scalar, checked((ushort)values.Count)); file.Write(scalar[..2]);
                foreach (byte[] entry in values.Values) file.Write(entry);
                long currentLink = file.Position; scalar.Clear(); file.Write(scalar);
                if (priorLink != 0) { file.Position = priorLink; W32(scalar, current); file.Write(scalar); }
                priorLink = currentLink; directory = next;
            }
            if (directory != 0) throw new FileMetadataMismatchException();
            file.Position = 4; W32(scalar, first); file.Write(scalar); file.Flush(flushToDisk: true);
        }
        VerifyTiff(plan, prepared, mark, token);
    }
}
