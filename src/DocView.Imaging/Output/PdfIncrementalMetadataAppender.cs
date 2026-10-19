using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace DocView.Imaging;

/// <summary>Обновление информации только добавлением по ISO 32000-1 7.5.6. Потоки содержимого, шрифтов и изображений не читает.</summary>
/// <remarks>Classic, hybrid and Flate cross-reference streams; direct and compressed information dictionaries.
/// Bounds are on metadata structure/expansion, independently of document bytes and page count. No full PDF object model.
/// Encryption/signatures/forms must already have been refused by the independent native inspector.</remarks>
internal static class PdfIncrementalMetadataAppender
{
    private const int DictionaryBytes = 256 * 1024, MaximumSections = 256, MaximumEntries = 2_000_000;
    private const long MetadataStreamBytes = 32L * 1024 * 1024;
    private static readonly Encoding Raw = Encoding.Latin1;
    private sealed record Section(long Offset, Dictionary<string, string> Trailer, long StreamStart = -1);
    private readonly record struct Entry(int Kind, long Location, int GenerationOrIndex);

    internal static void Append(FileStream file, string keywords, long maximumBytes, CancellationToken token)
    {
        long originalLength = file.Length;
        var reader = new Reader(file, token);
        long start = FindStart(file);
        var sections = new List<Section>(); var seen = new HashSet<long>();
        long next = start;
        while (next >= 0)
        {
            token.ThrowIfCancellationRequested();
            if (sections.Count >= MaximumSections || !seen.Add(next) || next >= originalLength) Refuse();
            var section = ReadSection(reader, next); sections.Add(section);
            next = section.Trailer.TryGetValue("Prev", out var previous) ? Number(previous) : -1;
        }
        // Более поздние записи trailer имеют приоритет; унаследованные записи доступны даже в разреженных добавочных обновлениях.
        var trailer = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var section in sections) foreach (var pair in section.Trailer) trailer.TryAdd(pair.Key, pair.Value);
        if (trailer.ContainsKey("Encrypt")) Refuse();
        if (!trailer.TryGetValue("Root", out var root)) Refuse();
        var rootReference = Reference(root!);
        long size = Number(trailer.GetValueOrDefault("Size") ?? "");
        if (size is < 1 or >= int.MaxValue) Refuse();
        if (rootReference.Id >= size) Refuse();
        Dictionary<string, string> info = [];
        if (trailer.TryGetValue("Info", out var oldInfo) && oldInfo != "null")
        {
            var reference = Reference(oldInfo);
            if (reference.Id >= size) Refuse();
            var entry = Resolve(reader, sections, reference.Id);
            if (entry.Kind == 1)
            {
                if (entry.GenerationOrIndex != reference.Generation) Refuse();
                reader.Seek(entry.Location); ReadHeader(reader, reference.Id, reference.Generation);
                info = reader.Dictionary(); reader.Expect("endobj");
            }
            else if (entry.Kind == 2 && reference.Generation == 0)
                info = ReadCompressedInfo(reader, sections, reference.Id, entry);
            else Refuse();
        }
        info["Keywords"] = "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(keywords)) + ">";
        foreach (string key in new[] { "Prev", "XRefStm", "Type", "W", "Index", "Length", "Filter", "DecodeParms" }) trailer.Remove(key);
        trailer["Size"] = (size + 1).ToString(CultureInfo.InvariantCulture);
        trailer["Info"] = $"{size} 0 R"; trailer["Prev"] = start.ToString(CultureInfo.InvariantCulture);
        string objectText = $"\n{size} 0 obj\n{Serialize(info)}\nendobj\n";
        long objectOffset = originalLength + 1, xrefOffset = originalLength + Raw.GetByteCount(objectText);
        if (objectOffset > 9_999_999_999L) Refuse();
        string update = objectText + $"xref\n{size} 1\n{objectOffset.ToString("D10", CultureInfo.InvariantCulture)} 00000 n \ntrailer\n{Serialize(trailer)}\nstartxref\n{xrefOffset}\n%%EOF\n";
        byte[] bytes = Raw.GetBytes(update);
        if (bytes.Length > DictionaryBytes * 3 || originalLength > maximumBytes - bytes.Length) Refuse();
        // Разбор и проверка завершаются до изменения. Ошибка добавления восстанавливает собственную подготовленную начальную часть.
        try { token.ThrowIfCancellationRequested(); file.Position = originalLength; file.Write(bytes); token.ThrowIfCancellationRequested(); file.Flush(true); }
        catch { file.SetLength(originalLength); file.Flush(true); throw; }
    }

    private static long FindStart(FileStream file)
    {
        int count = (int)Math.Min(64 * 1024, file.Length); byte[] tail = new byte[count];
        file.Position = file.Length - count; file.ReadExactly(tail);
        string text = Raw.GetString(tail); int eof = text.LastIndexOf("%%EOF", StringComparison.Ordinal);
        if (eof < 0 || text.AsSpan(eof + 5).IndexOfAnyExcept(" \t\r\n\0".AsSpan()) >= 0) Refuse();
        int start = text.LastIndexOf("startxref", eof, StringComparison.Ordinal);
        if (start < 0) Refuse();
        return Number(text[(start + 9)..eof].Trim());
    }

    private static Section ReadSection(Reader reader, long offset)
    {
        reader.Seek(offset); string first = reader.Token();
        if (first == "xref")
        {
            ReadClassic(reader, -1); return new(offset, reader.Dictionary());
        }
        _ = Number(first); _ = Number(reader.Token()); reader.Expect("obj");
        var dictionary = reader.Dictionary();
        if (dictionary.GetValueOrDefault("Type") != "/XRef") Refuse();
        reader.ExpectStreamStart(); return new(offset, dictionary, reader.Position);
    }

    private static Entry? ReadClassic(Reader reader, int wanted)
    {
        int total = 0; Entry? found = null;
        while (true)
        {
            string first = reader.Token(); if (first == "trailer") return found;
            long begin = Number(first), count = Number(reader.Token());
            if (begin < 0 || count < 0 || count > MaximumEntries - total || begin > int.MaxValue - count) Refuse();
            total += (int)count;
            for (int index = 0; index < count; index++)
            {
                long position = Number(reader.Token()), generation = Number(reader.Token()); string kind = reader.Token();
                if (position < 0 || generation is < 0 or > 65535 || kind is not ("n" or "f")) Refuse();
                if (begin + index == wanted)
                {
                    if (found is not null) Refuse();
                    found = new(kind == "n" ? 1 : 0, position, (int)generation);
                }
            }
        }
    }

    private static Entry Resolve(Reader reader, List<Section> sections, int wanted)
    {
        foreach (var section in sections)
        {
            Entry? result;
            if (section.StreamStart < 0)
            {
                reader.Seek(section.Offset); reader.Expect("xref"); result = ReadClassic(reader, wanted);
                if (section.Trailer.TryGetValue("XRefStm", out var supplement))
                {
                    var hybrid = ReadSection(reader, Number(supplement));
                    if (hybrid.StreamStart < 0) Refuse();
                    // Дополнительный поток имеет приоритет в файле с гибридными ссылками.
                    result = ReadXrefStream(reader, hybrid, wanted) ?? result;
                }
            }
            else result = ReadXrefStream(reader, section, wanted);
            if (result is not null) return result.Value;
        }
        Refuse(); return default;
    }

    private static Entry? ReadXrefStream(Reader reader, Section section, int wanted)
    {
        long[] widths = Numbers(section.Trailer.GetValueOrDefault("W") ?? "");
        if (widths.Length != 3 || widths.Any(width => width is < 0 or > 8) || widths.Sum() is < 1 or > 24) Refuse();
        int rowBytes = (int)widths.Sum();
        long[] ranges = section.Trailer.TryGetValue("Index", out var index) ? Numbers(index) : [0, Number(section.Trailer.GetValueOrDefault("Size") ?? "")];
        if (ranges.Length is 0 or > 2048 || (ranges.Length & 1) != 0) Refuse();
        using var decoded = OpenMetadataStream(reader, section);
        byte[] row = new byte[rowBytes + 1]; int total = 0; Entry? result = null;
        int predictor = Predictor(section.Trailer, rowBytes);
        byte[] previous = new byte[rowBytes];
        for (int range = 0; range < ranges.Length; range += 2)
        {
            long begin = ranges[range], count = ranges[range + 1];
            if (begin < 0 || count < 0 || count > MaximumEntries - total || begin > int.MaxValue - count) Refuse();
            total += (int)count;
            for (int n = 0; n < count; n++)
            {
                reader.CheckCancellation(); decoded.ReadExactly(row.AsSpan(0, rowBytes + (predictor == 1 ? 0 : 1)));
                Span<byte> data = row.AsSpan(predictor == 1 ? 0 : 1, rowBytes);
                if (predictor != 1)
                {
                    int filter = row[0]; if (filter > 4) Refuse();
                    for (int b = 0; b < rowBytes; b++)
                    {
                        int left = b == 0 ? 0 : data[b - 1], up = previous[b], upperLeft = b == 0 ? 0 : previous[b - 1];
                        data[b] = unchecked((byte)(data[b] + (filter switch { 0 => 0, 1 => left, 2 => up, 3 => (left + up) / 2, _ => Paeth(left, up, upperLeft) })));
                    }
                    data.CopyTo(previous);
                }
                if (begin + n == wanted)
                {
                    if (result is not null) Refuse();
                    int at = 0; long type = widths[0] == 0 ? 1 : Field(data, (int)widths[0], ref at);
                    long location = Field(data, (int)widths[1], ref at), generation = Field(data, (int)widths[2], ref at);
                    if (type is < 0 or > 2 || generation > int.MaxValue) Refuse();
                    result = new((int)type, location, (int)generation);
                }
            }
        }
        if (decoded.ReadByte() != -1) Refuse();
        return result;
    }

    private static int Predictor(Dictionary<string, string> dictionary, int columns)
    {
        if (!dictionary.TryGetValue("DecodeParms", out var raw) || raw == "null") return 1;
        raw = UnwrapSingleFilter(raw);
        if (raw == "null") return 1;
        using var memory = new MemoryStream(Raw.GetBytes(raw)); var parameters = new Reader(memory, default).Dictionary();
        int predictor = checked((int)Number(parameters.GetValueOrDefault("Predictor") ?? "1"));
        if (predictor == 1) return 1;
        if (predictor is < 10 or > 15 || Number(parameters.GetValueOrDefault("Columns") ?? "1") != columns ||
            Number(parameters.GetValueOrDefault("Colors") ?? "1") != 1 || Number(parameters.GetValueOrDefault("BitsPerComponent") ?? "8") != 8) Refuse();
        return predictor;
    }
    private static int Paeth(int a, int b, int c)
    { int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c); return pa <= pb && pa <= pc ? a : pb <= pc ? b : c; }
    private static long Field(ReadOnlySpan<byte> bytes, int width, ref int at)
    { long value = 0; for (int n = 0; n < width; n++) { if (value > (long.MaxValue >> 8)) Refuse(); value = (value << 8) | bytes[at++]; } return value; }

    private static Dictionary<string, string> ReadCompressedInfo(Reader reader, List<Section> sections, int wanted, Entry entry)
    {
        if (entry.Location is < 1 or > int.MaxValue) Refuse();
        var container = Resolve(reader, sections, (int)entry.Location);
        if (container.Kind != 1 || container.GenerationOrIndex != 0) Refuse();
        reader.Seek(container.Location); ReadHeader(reader, (int)entry.Location, 0); var dictionary = reader.Dictionary();
        long count = Number(dictionary.GetValueOrDefault("N") ?? ""), first = Number(dictionary.GetValueOrDefault("First") ?? "");
        if (dictionary.GetValueOrDefault("Type") != "/ObjStm" || count is < 1 or > 100_000 || first is < 1 or > MetadataStreamBytes || entry.GenerationOrIndex >= count) Refuse();
        if (Predictor(dictionary, 1) != 1) Refuse();
        reader.ExpectStreamStart(); var section = new Section(container.Location, dictionary, reader.Position);
        using var decoded = OpenMetadataStream(reader, section);
        // Один ограниченный временный буфер метаданных обеспечивает поиск внутри сжатого информационного объекта, но не документа.
        using var spool = new MemoryStream(); byte[] buffer = new byte[64 * 1024]; int read;
        while ((read = decoded.Read(buffer)) != 0)
        { reader.CheckCancellation(); if (spool.Length > MetadataStreamBytes - read) Refuse(); spool.Write(buffer, 0, read); }
        spool.Position = 0; var objectReader = new Reader(spool, reader.Cancellation); long selectedOffset = -1;
        for (int n = 0; n < count; n++)
        {
            long id = Number(objectReader.Token()), offset = Number(objectReader.Token());
            if (offset < 0 || offset > spool.Length - first) Refuse();
            if (n == entry.GenerationOrIndex) { if (id != wanted) Refuse(); selectedOffset = offset; }
        }
        if (objectReader.Position > first || selectedOffset < 0) Refuse();
        objectReader.Seek(first + selectedOffset); return objectReader.Dictionary();
    }

    private static Stream OpenMetadataStream(Reader reader, Section section)
    {
        long length = Number(section.Trailer.GetValueOrDefault("Length") ?? "");
        if (length < 0 || length > MetadataStreamBytes || section.StreamStart < 0 || length > reader.Length - section.StreamStart) Refuse();
        reader.Seek(section.StreamStart); var slice = new Slice(reader.Stream, length);
        string filter = section.Trailer.GetValueOrDefault("Filter") ?? "null";
        filter = UnwrapSingleFilter(filter);
        if (filter is "null") return slice;
        if (filter is "/FlateDecode" or "/Fl") return new ZLibStream(slice, CompressionMode.Decompress);
        slice.Dispose(); Refuse(); return null!;
    }
    private sealed class Slice(Stream stream, long remaining) : Stream
    {
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        public override int Read(Span<byte> buffer)
        { int count = stream.Read(buffer[..(int)Math.Min(buffer.Length, remaining)]); remaining -= count; return count; }
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { } public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException(); public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    private static void ReadHeader(Reader reader, int id, int generation)
    { if (Number(reader.Token()) != id || Number(reader.Token()) != generation) Refuse(); reader.Expect("obj"); }
    private static long Number(string value)
    { if (!long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long number) || number < 0) Refuse(); return number; }
    private static (int Id, int Generation) Reference(string value)
    {
        using var input = new MemoryStream(Raw.GetBytes(value)); var reader = new Reader(input, default);
        long id = Number(reader.Token()), generation = Number(reader.Token()); reader.Expect("R");
        if (id is < 1 or > int.MaxValue || generation > 65535 || reader.Token() != "") Refuse();
        return ((int)id, (int)generation);
    }
    private static long[] Numbers(string value)
    {
        using var input = new MemoryStream(Raw.GetBytes(value)); var reader = new Reader(input, default); reader.Expect("[");
        var numbers = new List<long>(); string item;
        while ((item = reader.Token()) != "]") { if (item == "" || numbers.Count >= 2048) Refuse(); numbers.Add(Number(item)); }
        if (reader.Token() != "") Refuse(); return numbers.ToArray();
    }
    private static string UnwrapSingleFilter(string value)
    {
        if (!value.StartsWith('[')) return value;
        using var input = new MemoryStream(Raw.GetBytes(value)); var reader = new Reader(input, default);
        reader.Expect("["); string item = reader.RawValue(); reader.Expect("]");
        if (reader.Token() != "") Refuse(); return item;
    }
    private static string Serialize(Dictionary<string, string> values) => "<<\n" + string.Join("\n", values.Select(pair => "/" + EncodeName(pair.Key) + " " + pair.Value)) + "\n>>";
    private static string EncodeName(string name) => string.Concat(name.Select(character => character is >= '!' and <= '~' && !"#%()/<>[]{}".Contains(character) ? character.ToString() : "#" + ((byte)character).ToString("X2", CultureInfo.InvariantCulture)));
    private static void Refuse() => throw new UnsupportedDocumentFeaturesException();

    /// <summary>Чтение лексем с позиционированием; значения словаря сохраняют точные байты при ограниченных глубине и объёме метаданных.</summary>
    private sealed class Reader(Stream stream, CancellationToken cancellation)
    {
        internal Stream Stream => stream; internal CancellationToken Cancellation => cancellation;
        internal long Position => stream.Position; internal long Length => stream.Length;
        internal void CheckCancellation() => cancellation.ThrowIfCancellationRequested();
        internal void Seek(long position) { if (position < 0 || position >= stream.Length) Refuse(); stream.Position = position; }
        private int Peek() { int value = stream.ReadByte(); if (value >= 0) stream.Position--; return value; }
        private static bool Space(int value) => value is 0 or 9 or 10 or 12 or 13 or 32;
        private static bool Delimiter(int value) => value < 0 || Space(value) || "()<>[]{}/%".Contains((char)value);
        private void Skip()
        {
            while (true)
            {
                cancellation.ThrowIfCancellationRequested(); int c = Peek();
                if (Space(c)) { stream.ReadByte(); continue; }
                if (c != '%') return;
                int count = 0; while ((c = stream.ReadByte()) >= 0 && c is not (10 or 13)) if (++count > DictionaryBytes) Refuse();
            }
        }
        internal string Token()
        {
            Skip(); int first = stream.ReadByte(); if (first < 0) return "";
            var text = new StringBuilder(); text.Append((char)first);
            if (first is '<' or '>') { if (Peek() == first) text.Append((char)stream.ReadByte()); return text.ToString(); }
            if (first != '/' && Delimiter(first)) return text.ToString();
            while (!Delimiter(Peek())) { if (text.Length >= DictionaryBytes) Refuse(); text.Append((char)stream.ReadByte()); }
            return text.ToString();
        }
        internal void Expect(string token) { if (Token() != token) Refuse(); }
        internal void ExpectStreamStart()
        {
            Expect("stream"); int c = stream.ReadByte();
            if (c == 13) { if (Peek() == 10) stream.ReadByte(); } else if (c != 10) Refuse();
        }
        internal Dictionary<string, string> Dictionary()
        {
            Skip(); long start = stream.Position; Expect("<<"); var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            while (true)
            {
                if (stream.Position - start > DictionaryBytes || entries.Count >= 1024) Refuse();
                string key = Token(); if (key == ">>") return entries;
                if (!key.StartsWith('/') || key.Length < 2) Refuse();
                string decoded = DecodeName(key[1..]); Skip(); long begin = stream.Position; Value(0, begin);
                long end = stream.Position; if (end - start > DictionaryBytes) Refuse();
                byte[] raw = new byte[(int)(end - begin)]; stream.Position = begin; stream.ReadExactly(raw);
                if (!entries.TryAdd(decoded, Raw.GetString(raw))) Refuse();
            }
        }
        internal string RawValue()
        {
            Skip(); long begin = stream.Position; Value(0, begin); long end = stream.Position;
            if (end - begin > DictionaryBytes) Refuse(); byte[] bytes = new byte[(int)(end - begin)];
            stream.Position = begin; stream.ReadExactly(bytes); return Raw.GetString(bytes);
        }
        private void Value(int depth, long start)
        {
            if (depth > 32 || stream.Position - start > DictionaryBytes) Refuse();
            string value = Token(); if (value == "") Refuse();
            if (value == "<<" || value == "[")
            {
                string end = value == "<<" ? ">>" : "]";
                while (true) { long position = stream.Position; if (Token() == end) return; stream.Position = position; Value(depth + 1, start); }
            }
            else if (value == "(")
            {
                int balance = 1, c = -1;
                while (balance != 0)
                {
                    if (stream.Position - start > DictionaryBytes || (c = stream.ReadByte()) < 0) Refuse();
                    if (c == '\\') { if (stream.ReadByte() < 0) Refuse(); }
                    else if (c == '(') { if (++balance > 32) Refuse(); }
                    else if (c == ')') balance--;
                }
            }
            else if (value == "<")
            {
                int c; while ((c = stream.ReadByte()) != '>')
                { if (c < 0 || stream.Position - start > DictionaryBytes || (!Space(c) && !Uri.IsHexDigit((char)c))) Refuse(); }
            }
            else if (value is ">>" or "]" or ")" or ">") Refuse();
            else if (long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            {
                long position = stream.Position; string generation = Token();
                if (!long.TryParse(generation, NumberStyles.None, CultureInfo.InvariantCulture, out _) || Token() != "R") stream.Position = position;
            }
        }
        private static string DecodeName(string value)
        {
            var decoded = new StringBuilder();
            for (int index = 0; index < value.Length; index++)
            {
                char c = value[index];
                if (c == '#') { if (index + 2 >= value.Length) Refuse(); if (!byte.TryParse(value.AsSpan(index + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte b)) Refuse(); c = (char)b; index += 2; }
                decoded.Append(c);
            }
            return decoded.ToString();
        }
    }
}
