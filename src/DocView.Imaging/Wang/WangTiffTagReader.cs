using System.Buffers.Binary;

namespace DocView.Imaging;

/// <summary>Ограниченный доступ к тегу Wang выбранной IFD только рабочего процесса без общих регистраций тегов TIFF в процессе.</summary>
/// <remarks>Classic TIFF only, matching the current source-preparation contract. The caller owns a protected
/// seekable read stream; source content is never changed/disposed here. Checks the tag count/offset before its
/// allocation instead of letting a generic decoder first materialize an unbounded custom tag. Directory headers
/// use the TIFF byte order; the Wang envelope's own byte order is handled separately by its codec. Null means
/// this selected IFD has no tag, not that malformed/unsupported data may be dropped. No linked file is opened.</remarks>
public static class WangTiffTagReader
{
    /// <summary>Обходит выбранные теги за один полный проход цепочки IFD; заимствованный тег используется только во время обработчика.</summary>
    /// <remarks>Full-document group inspection calls this with unique ascending indices. No raster decoder is
    /// opened. Only one bounded tag is allocated at a time; cycle/range/count failures invalidate the whole read.</remarks>
    public static void VisitPages(Stream source, int expectedPages, IReadOnlyList<int> selected, Action<int, byte[]?> visit,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(selected); ArgumentNullException.ThrowIfNull(visit);
        if (!source.CanRead || !source.CanSeek || expectedPages is < 1 or > short.MaxValue + 1 || selected.Count is < 1 || selected.Count > expectedPages)
            throw new ArgumentException("Invalid TIFF group source.");
        int previous = -1;
        foreach (int index in selected)
        { if (index <= previous || index >= expectedPages) throw new ArgumentException("Invalid TIFF group indices."); previous = index; }
        var header = Header(source); uint directory = header.First; var seen = new HashSet<uint>();
        Span<byte> buffer = stackalloc byte[4]; int selectedPosition = 0;
        for (int page = 0; page < expectedPages; page++)
        {
            token.ThrowIfCancellationRequested();
            if (directory < 8 || !seen.Add(directory)) throw new InvalidDataException("Invalid TIFF directory chain.");
            ReadAt(source, directory, buffer[..2]); int count = U16(buffer, header.Little);
            long next = (long)directory + 2 + 12L * count;
            if (next > source.Length - 4) throw new InvalidDataException("Truncated TIFF directory.");
            if (selectedPosition < selected.Count && selected[selectedPosition] == page)
            { visit(page, ReadDirectory(source, directory, header.Little, token)); selectedPosition++; }
            ReadAt(source, next, buffer); directory = U32(buffer, header.Little);
        }
        if (directory != 0 || selectedPosition != selected.Count) throw new InvalidDataException("TIFF page count changed.");
    }

    /// <summary>Читает только тег выбранной директории; возвращённые байты передаются владельцу проверки рабочего процесса.</summary>
    public static byte[]? Read(Stream source, int pageIndex, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek || pageIndex is < 0 or > short.MaxValue) throw new ArgumentException("Invalid TIFF tag source.");
        token.ThrowIfCancellationRequested(); var header = Header(source);
        bool little = header.Little; uint directory = header.First; var seen = new HashSet<uint>(); Span<byte> buffer = stackalloc byte[4];
        for (int page = 0; page <= pageIndex; page++)
        {
            token.ThrowIfCancellationRequested();
            if (directory < 8 || !seen.Add(directory)) throw new InvalidDataException("Invalid TIFF directory chain.");
            ReadAt(source, directory, buffer[..2]); int count = U16(buffer, little);
            long next = (long)directory + 2 + 12L * count;
            // Check the complete directory range before seeking/skipping, without allocating its entry table.
            if (next > source.Length - 4) throw new InvalidDataException("Truncated TIFF directory.");
            if (page != pageIndex) { ReadAt(source, next, buffer); directory = U32(buffer, little); continue; }
            return ReadDirectory(source, directory, little, token);
        }
        throw new InvalidDataException("Missing selected TIFF directory.");

    }

    /// <summary>Читает независимо выбранную директорию формата без обхода предыдущих страниц; возвращённый буфер переходит вызывающей стороне.</summary>
    /// <remarks>TIFF output verification calls this with its reader's actual current-directory offset. The
    /// stream is borrowed/read-only; header, complete IFD and tag byte ranges are checked before allocation.</remarks>
    public static byte[]? ReadDirectory(Stream source, long directoryOffset, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead || !source.CanSeek) throw new ArgumentException("Invalid TIFF tag source.");
        token.ThrowIfCancellationRequested();
        return ReadDirectory(source, directoryOffset, Header(source).Little, token);
    }

    private static (bool Little, uint First) Header(Stream source)
    {
        Span<byte> header = stackalloc byte[8]; ReadAt(source, 0, header);
        bool little = header[0] == (byte)'I' && header[1] == (byte)'I';
        if (!little && !(header[0] == (byte)'M' && header[1] == (byte)'M') || U16(header[2..], little) != 42)
            throw WangReadFailure.Refuse("TiffAnnotationTag", "TiffHeaderVariantUnsupported", actual: U16(header[2..], little));
        return (little, U32(header[4..], little));
    }

    /// <summary>Ограничивает поиск выбранного тега и выделение байтов, сохраняя встроенные пустые и повреждённые теги для явной обработки оболочки.</summary>
    private static byte[]? ReadDirectory(Stream source, long directory, bool little, CancellationToken token)
    {
        if (directory < 8) throw new InvalidDataException("Invalid TIFF directory offset.");
        Span<byte> buffer = stackalloc byte[12]; ReadAt(source, directory, buffer[..2]); int count = U16(buffer, little);
        if (directory > source.Length - 6 - count * 12L) throw new InvalidDataException("Truncated TIFF directory.");
        bool found = false; uint bytes = 0, offset = 0; byte[]? inline = null;
        for (int entry = 0; entry < count; entry++)
        {
            if ((entry & 255) == 0) token.ThrowIfCancellationRequested();
            ReadAt(source, directory + 2 + 12L * entry, buffer);
            if (U16(buffer, little) != 32932) continue;
            if (found) throw WangReadFailure.Refuse("TiffAnnotationTag", "DuplicateAnnotationTag");
            if (U16(buffer[2..], little) is not (1 or 7))
                throw WangReadFailure.Refuse("TiffAnnotationTag", "AnnotationTagTypeUnsupported", actual: U16(buffer[2..], little));
            found = true; bytes = U32(buffer[4..], little); offset = U32(buffer[8..], little);
            if (bytes > WangAnnotationEnvelope.MaximumBytes)
                throw WangReadFailure.Refuse("TiffAnnotationTag", "AnnotationTagByteBudgetExceeded", expected: WangAnnotationEnvelope.MaximumBytes, actual: bytes);
            if (bytes <= 4) inline = buffer.Slice(8, (int)bytes).ToArray();
        }
        if (!found) return null;
        if (inline is not null) return inline;
        if (offset < 8 || bytes > source.Length - offset)
            throw PageReadFailure.Invalid("TiffAnnotationTag", "AnnotationTagRangeOutsideFile", bytes, Math.Max(0, source.Length - offset));
        var result = new byte[(int)bytes]; ReadAt(source, offset, result); token.ThrowIfCancellationRequested(); return result;
    }

    private static void ReadAt(Stream source, long offset, Span<byte> destination)
    {
        if (offset < 0 || offset > source.Length - destination.Length) throw new InvalidDataException("Invalid TIFF record offset.");
        source.Position = offset; source.ReadExactly(destination);
    }
    private static ushort U16(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt16LittleEndian(bytes) : BinaryPrimitives.ReadUInt16BigEndian(bytes);
    private static uint U32(ReadOnlySpan<byte> bytes, bool little) => little ? BinaryPrimitives.ReadUInt32LittleEndian(bytes) : BinaryPrimitives.ReadUInt32BigEndian(bytes);
}
