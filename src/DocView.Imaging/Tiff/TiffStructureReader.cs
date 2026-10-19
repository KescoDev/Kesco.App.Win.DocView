using System.Buffers.Binary;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Ограниченный паспорт только для чтения. Не меняет допуск кодека и не принимает произвольные метаданные.</summary>
internal static class TiffStructureReader
{
    private static readonly HashSet<int> allowed = [256, 257, 258, 259, 262, 273, 274, 277, 278, 279, 284, 322, 323, 324, 325, 32932];
    internal static TiffStructureDiagnostic Read(Stream source, int page, long? selected)
    {
        long position = source.Position, bytes = source.Length; string order = "Unknown", status = "HeaderIncomplete";
        int magic = 0; bool big = false, little = true, truncated = false; long? first = null, count = null;
        var tags = new List<TiffTagDiagnostic>();
        try
        {
            Span<byte> buffer = stackalloc byte[20]; Span<byte> numeric = stackalloc byte[32];
            void ReadAt(long offset, Span<byte> destination)
            {
                if (offset < 0 || offset > bytes - destination.Length) throw new InvalidDataException();
                source.Position = offset; source.ReadExactly(destination);
            }
            long Number(ReadOnlySpan<byte> value, int width) => width switch
            {
                1 => value[0],
                2 => little ? BinaryPrimitives.ReadUInt16LittleEndian(value) : BinaryPrimitives.ReadUInt16BigEndian(value),
                4 => little ? BinaryPrimitives.ReadUInt32LittleEndian(value) : BinaryPrimitives.ReadUInt32BigEndian(value),
                8 => checked((long)(little ? BinaryPrimitives.ReadUInt64LittleEndian(value) : BinaryPrimitives.ReadUInt64BigEndian(value))),
                _ => throw new InvalidDataException()
            };
            ReadAt(0, buffer[..8]);
            if (buffer[0] == 'I' && buffer[1] == 'I') { little = true; order = "LittleEndian"; }
            else if (buffer[0] == 'M' && buffer[1] == 'M') { little = false; order = "BigEndian"; }
            else { status = "InvalidByteOrder"; return Finish(); }
            magic = (int)Number(buffer[2..], 2); big = magic == 43;
            if (magic is not (42 or 43)) { status = "InvalidMagic"; return Finish(); }
            if (big)
            {
                if (Number(buffer[4..], 2) != 8 || Number(buffer[6..], 2) != 0) { status = "InvalidBigTiffHeader"; return Finish(); }
                ReadAt(8, buffer[..8]); first = Number(buffer, 8);
            }
            else first = Number(buffer[4..], 4);
            if (selected is null) { status = "HeaderCapturedDirectoryNotSelected"; return Finish(); }
            int countWidth = big ? 8 : 2, entryWidth = big ? 20 : 12, inlineWidth = big ? 8 : 4;
            ReadAt(selected.Value, buffer[..countWidth]); count = Number(buffer, countWidth);
            long available = Math.Max(0, bytes - selected.Value - countWidth) / entryWidth;
            long inspected = Math.Min(count.Value, Math.Min(available, 256));
            truncated = inspected != count.Value;
            for (int index = 0; index < inspected; index++)
            {
                ReadAt(checked(selected.Value + countWidth + entryWidth * (long)index), buffer[..entryWidth]);
                int id = (int)Number(buffer, 2), type = (int)Number(buffer[2..], 2);
                if (!allowed.Contains(id)) continue;
                long items = Number(buffer[4..], big ? 8 : 4), value = Number(buffer[(big ? 12 : 8)..], inlineWidth);
                if (tags.Count == 16) { truncated = true; continue; }
                int width = type switch { 1 or 7 => 1, 3 => 2, 4 => 4, 16 or 18 => 8, _ => 0 };
                var values = new List<long>();
                // Не читаем данные аннотаций и массивы полос или плиток. Только небольшие технические скалярные поля.
                if (width > 0 && id is not (273 or 279 or 324 or 325 or 32932) && items is > 0 and <= 4)
                {
                    int size = checked((int)items * width);
                    if (size <= inlineWidth) buffer.Slice(big ? 12 : 8, size).CopyTo(numeric);
                    else ReadAt(value, numeric[..size]);
                    for (int n = 0; n < items; n++) values.Add(Number(numeric[(n * width)..], width));
                }
                tags.Add(new(id, type, items, value, values.ToArray()));
            }
            status = inspected < count.Value ? "DirectoryBudgetOrBounds" : "SelectedDirectoryCaptured";
        }
        catch (Exception error) when (error is IOException or OverflowException or ArgumentException)
        { truncated = true; status = "StructureReadIncomplete"; }
        finally { source.Position = position; }
        return Finish();
        TiffStructureDiagnostic Finish() => new(bytes, order, magic, big, first, page, selected, count,
            tags.ToArray(), tags.Count, Math.Max(0, (count ?? tags.Count) - tags.Count), truncated, status);
    }
}
