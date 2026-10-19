using System.Buffers.Binary;
using System.Text;

namespace DocView.Imaging;

/// <summary>Адресная и явная структурная запись Wang только рабочего процесса с сохранением нетронутых байтов.</summary>
/// <remarks>Caller owns patches, cancellation and the returned output buffer. No source string/tag/model mutates;
/// text is encoded once with one terminal NUL. Unknown descriptors/reserved fields keep their original bytes.
/// Nontrivial changes require a supported affected mark and unambiguous fields; only explicit group/index
/// patches may insert an absent known label. Unrelated opaque marks
/// pass through. Empty patches preserve the whole original, including malformed tags. This is not an author
/// permission, renderer or keep/burn/remove decision. New records/removals require explicit structural arguments.
/// Native file publication belongs to its
/// separately owned adapter; use outside the UI context. Output and temporary changed records are each bounded
/// by the 16 MiB tag budget, with cancellation at record/point/tail boundaries.</remarks>
public static partial class WangAnnotationValueWriter
{
    /// <summary>Переписывает только явно выбранные существующие поля после проверки полного набора изменений.</summary>
    /// <exception cref="UnsupportedDocumentFeaturesException">An affected mark/profile/field is opaque, ambiguous or outside codec budgets.</exception>
    public static byte[] Rewrite(WangAnnotationValues source, IReadOnlyDictionary<int, WangAnnotationPatch> patches, CancellationToken token = default)
        => Rewrite(source, patches, [], [], token);

    /// <summary>Применяет правки, явные удаления исходных номеров и поддерживаемые добавления в одном ограниченном выходном теге.</summary>
    /// <remarks>Untouched original records preserve byte content/order, including opaque marks. Complete framing
    /// is required for structural changes. Unknown ordinals, duplicate removals, edit/removal collisions and
    /// unsupported new records fail before output publication; original source metadata is never modified.</remarks>
    public static byte[] Rewrite(WangAnnotationValues source, IReadOnlyDictionary<int, WangAnnotationPatch> patches,
        IReadOnlyCollection<int> removedOrdinals, IReadOnlyList<WangNewAnnotationMark> added, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(patches);
        ArgumentNullException.ThrowIfNull(removedOrdinals); ArgumentNullException.ThrowIfNull(added); token.ThrowIfCancellationRequested();
        if (patches.Count > WangAnnotationEnvelope.MaximumRecords || removedOrdinals.Count > WangAnnotationEnvelope.MaximumRecords ||
            added.Count > WangAnnotationEnvelope.MaximumRecords) throw new UnsupportedDocumentFeaturesException();
        var selected = new Dictionary<int, WangAnnotationPatch>();
        foreach (var pair in patches)
        {
            token.ThrowIfCancellationRequested(); ArgumentNullException.ThrowIfNull(pair.Value);
            if (pair.Value != new WangAnnotationPatch()) selected.Add(pair.Key, pair.Value);
        }
        if (selected.Count == 0 && removedOrdinals.Count == 0 && added.Count == 0)
        { byte[] original = source.Original.CopyOriginal(); token.ThrowIfCancellationRequested(); return original; }
        if (source.Original.Issue != WangAnnotationEnvelopeIssue.None) throw new UnsupportedDocumentFeaturesException();
        var marks = source.Marks.ToDictionary(mark => mark.Ordinal); var changes = new Dictionary<WangAnnotationBlock, byte[]>(ReferenceEqualityComparer.Instance);
        var inserted = new Dictionary<WangAnnotationBlock, List<byte[]>>(ReferenceEqualityComparer.Instance);
        var removed = new HashSet<int>();
        foreach (int ordinal in removedOrdinals)
        {
            token.ThrowIfCancellationRequested();
            if (!marks.ContainsKey(ordinal) || !removed.Add(ordinal) || selected.ContainsKey(ordinal)) throw new UnsupportedDocumentFeaturesException();
        }
        long total = source.Original.OriginalLength == 0 ? 8 : source.Original.OriginalLength;
        int recordCount = source.Original.Blocks.Length;
        foreach (var block in source.Original.Blocks)
            if (block.MarkOrdinal is { } ordinal && removed.Contains(ordinal)) { total -= block.Length; recordCount--; }
        var encoding = WangAnnotationValueReader.EncodingFor(source.SourceCodePage);
        foreach (var pair in selected)
        {
            token.ThrowIfCancellationRequested();
            if (!marks.TryGetValue(pair.Key, out var mark) || mark.Attributes is null || mark.Issues.Length != 0)
                throw new UnsupportedDocumentFeaturesException();
            var patch = pair.Value;
            if (patch.Attributes is { } attributes) Replace(mark.AttributeRecord, () => Attributes(source.Original, mark, attributes, encoding));
            if (patch.Text is { } text)
            {
                if (mark.Text is null || text.Reserved != mark.Text.Reserved || !text.Tail.Span.SequenceEqual(mark.Text.Tail.Span)) throw new UnsupportedDocumentFeaturesException();
                Replace(Named(mark, "OiAnText"), () => Text(text, encoding));
            }
            if (patch.Points is { } points)
            {
                if (mark.Points is null) throw new UnsupportedDocumentFeaturesException();
                Replace(Named(mark, "OiAnoDat"), () => Points(points, token));
            }
            if (patch.Rotation is { } rotation)
            {
                if (mark.Rotation is null || rotation.Reserved1 != mark.Rotation.Reserved1 || rotation.Reserved2 != mark.Rotation.Reserved2 ||
                    !rotation.Tail.SequenceEqual(mark.Rotation.Tail)) throw new UnsupportedDocumentFeaturesException();
                Replace(Named(mark, "OiAnoDat"), () => Rotation(rotation, token));
            }
            if (patch.Group is { } group) ReplaceOrAddLabel(mark, "OiGroup", group);
            if (patch.Index is { } index) ReplaceOrAddLabel(mark, "OiIndex", index);
        }
        var appended = CompileNewRecords(added, encoding, ref total, ref recordCount, token);
        var output = new byte[checked((int)total)];
        if (source.Original.OriginalLength == 0) { U32(output, 0, WangAnnotationEnvelope.SupportedHeader); U32(output, 4, 1); }
        else source.Original.BorrowPrefix().Span.CopyTo(output);
        int offset = 8;
        foreach (var block in source.Original.Blocks)
        {
            token.ThrowIfCancellationRequested();
            if (block.MarkOrdinal is { } ordinal && removed.Contains(ordinal)) continue;
            ReadOnlyMemory<byte> record = changes.TryGetValue(block, out var changed) ? changed : source.Original.BorrowRecord(block);
            record.Span.CopyTo(output.AsSpan(offset)); offset += record.Length;
            if (inserted.TryGetValue(block, out var additions))
                foreach (byte[] addition in additions)
                { token.ThrowIfCancellationRequested(); addition.CopyTo(output.AsSpan(offset)); offset += addition.Length; }
        }
        foreach (byte[] record in appended) { token.ThrowIfCancellationRequested(); record.CopyTo(output.AsSpan(offset)); offset += record.Length; }
        if (offset != output.Length) throw new InvalidDataException("Annotation output length mismatch.");
        token.ThrowIfCancellationRequested(); return output;

        // Изменённое содержимое мало, кроме проверенных окончаний поворота; учитываем суммарный размер до принятия каждой записи во владение.
        void Replace(WangAnnotationBlock block, Func<byte[]> createPayload)
        {
            if (changes.ContainsKey(block)) throw new UnsupportedDocumentFeaturesException();
            byte[] payload = createPayload(); int prefix = 8 + block.DescriptorSize;
            if (block.Kind == 5) prefix = 8;
            long next = total - block.Length + prefix + payload.Length;
            if (next > WangAnnotationEnvelope.MaximumBytes) throw new UnsupportedDocumentFeaturesException();
            var record = new byte[checked(prefix + payload.Length)]; source.Original.BorrowRecord(block).Span[..prefix].CopyTo(record);
            if (block.Kind == 5) BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), payload.Length);
            else BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(16), payload.Length);
            payload.CopyTo(record.AsSpan(prefix)); changes.Add(block, record); total = next;
        }

        // Изменения стиля текущего автора должны работать на поддерживаемых отметках, где источник не задал подпись.
        // Вставляем только явно изменённое известное поле; неизвестные записи и ресурсы никогда не создаются искусственно.
        void ReplaceOrAddLabel(WangAnnotationMark mark, string name, string value)
        {
            var existing = mark.NamedRecords.Where(record => record.Name == name).Take(2).ToArray();
            if (existing.Length > 1) throw new UnsupportedDocumentFeaturesException();
            byte[] payload = EncodeTerminated(value, encoding, WangAnnotationValueReader.MaximumLabelBytes);
            if (existing.Length == 1) { Replace(existing[0], () => payload); return; }
            var after = mark.NamedRecords.IsDefaultOrEmpty ? mark.AttributeRecord : mark.NamedRecords[^1];
            byte[] record = NewRecord(6, name, payload, ref total, ref recordCount);
            if (!inserted.TryGetValue(after, out var additions)) inserted.Add(after, additions = []);
            additions.Add(record);
        }
    }
    /// <summary>Отклоняет вставку и неоднозначную замену полей, кроме подписей; новые ресурсы, текст и геометрия требуют отдельного контракта создания.</summary>
    private static WangAnnotationBlock Named(WangAnnotationMark mark, string name)
    {
        var records = mark.NamedRecords.Where(record => record.Name == name).Take(2).ToArray();
        return records.Length == 1 ? records[0] : throw new UnsupportedDocumentFeaturesException();
    }
    /// <summary>Сохраняет зарезервированные скалярные значения и неизменные байты имени шрифта; переписывает только проверенные постоянные смещения.</summary>
    private static byte[] Attributes(WangAnnotationEnvelope envelope, WangAnnotationMark mark, WangMarkAttributes value, Encoding? encoding)
    {
        var previous = mark.Attributes!;
        if (value.Kind != previous.Kind || !WangAnnotationValueReader.KnownKind(value.Kind) || value.Font is null || value.Reserved1 != previous.Reserved1 || value.Reserved2 != previous.Reserved2 ||
            value.Reserved3 != previous.Reserved3 || value.Reserved4 != previous.Reserved4 || value.ReservedTail.IsDefault ||
            !value.ReservedTail.SequenceEqual(previous.ReservedTail)) throw new UnsupportedDocumentFeaturesException();
        byte[] bytes = envelope.BorrowPayload(mark.AttributeRecord).ToArray();
        WriteAttributes(bytes, value);
        if (value.Font.Face != previous.Font.Face)
        {
            if (value.Font.Face is null) throw new UnsupportedDocumentFeaturesException();
            byte[] face = EncodeTerminated(value.Font.Face, encoding, 32); bytes.AsSpan(76, 32).Clear(); face.CopyTo(bytes.AsSpan(76));
        }
        return bytes;
    }
    /// <summary>Записывает поддерживаемые изменяемые значения без замены зарезервированных полей и заполнения имени шрифта.</summary>
    private static void WriteAttributes(Span<byte> bytes, WangMarkAttributes value)
    {
        I32(bytes, 4, value.Bounds.Left); I32(bytes, 8, value.Bounds.Top); I32(bytes, 12, value.Bounds.Right); I32(bytes, 16, value.Bounds.Bottom);
        U32(bytes, 20, value.PrimaryColor); U32(bytes, 24, value.SecondaryColor); I32(bytes, 28, value.Highlighting); I32(bytes, 32, value.Transparent); U32(bytes, 36, value.LineWidth);
        var font = value.Font; I32(bytes, 48, font.Height); I32(bytes, 52, font.Width); I32(bytes, 56, font.Escapement); I32(bytes, 60, font.Orientation); I32(bytes, 64, font.Weight);
        bytes[68] = font.Italic; bytes[69] = font.Underline; bytes[70] = font.Strikeout; bytes[71] = font.Charset;
        bytes[72] = font.OutPrecision; bytes[73] = font.ClipPrecision; bytes[74] = font.Quality; bytes[75] = font.PitchAndFamily;
        I32(bytes, 112, value.UnixSeconds); I32(bytes, 116, value.Visible);
    }
    /// <summary>Каноническое кодирование текста с учётом байтов сохраняет неразобранные конечные байты без изменения исходного Value.</summary>
    private static byte[] Text(WangMarkText value, Encoding? encoding)
    {
        if (value.Value is null) throw new UnsupportedDocumentFeaturesException();
        byte[] text = EncodeTerminated(value.Value, encoding, WangAnnotationValueReader.MaximumTextBytes);
        if (value.Tail.Length > WangAnnotationEnvelope.MaximumBytes - 16 - text.Length) throw new UnsupportedDocumentFeaturesException();
        var bytes = new byte[16 + text.Length + value.Tail.Length]; I32(bytes, 0, value.Orientation); U32(bytes, 4, value.Reserved); U32(bytes, 8, value.CreationScale); U32(bytes, 12, (uint)text.Length);
        text.CopyTo(bytes.AsSpan(16)); value.Tail.Span.CopyTo(bytes.AsSpan(16 + text.Length)); return bytes;
    }
    /// <summary>Кодирует проверенную относительную геометрию с точными количеством и ёмкостью, без системного Marshal и угаданных отсутствующих точек.</summary>
    private static byte[] Points(WangMarkPoints value, CancellationToken token)
    {
        if (value.Values.IsDefault || value.Values.Length > WangAnnotationValueReader.MaximumPoints || value.Capacity != value.Values.Length) throw new UnsupportedDocumentFeaturesException();
        var bytes = new byte[8 + 8 * value.Values.Length]; I32(bytes, 0, value.Capacity); I32(bytes, 4, value.Values.Length);
        for (int index = 0; index < value.Values.Length; index++)
        { if ((index & 255) == 0) token.ThrowIfCancellationRequested(); I32(bytes, 8 + 8 * index, value.Values[index].X); I32(bytes, 12 + 8 * index, value.Values[index].Y); }
        return bytes;
    }
    /// <summary>Переписывает проверенные поворот и плотность без отбрасывания зарезервированных конечных значений формата.</summary>
    private static byte[] Rotation(WangMarkRotation value, CancellationToken token)
    {
        if (value.Rotation is < 1 or > 8 || value.Tail.IsDefault || value.Tail.Length > (WangAnnotationEnvelope.MaximumBytes - 32) / 4) throw new UnsupportedDocumentFeaturesException();
        var bytes = new byte[32 + 4 * value.Tail.Length]; I32(bytes, 0, value.Rotation); I32(bytes, 4, value.Scale); I32(bytes, 8, value.HorizontalResolution); I32(bytes, 12, value.VerticalResolution);
        I32(bytes, 16, value.OriginalHorizontalResolution); I32(bytes, 20, value.OriginalVerticalResolution); I32(bytes, 24, value.Reserved1); I32(bytes, 28, value.Reserved2);
        for (int index = 0; index < value.Tail.Length; index++) { if ((index & 255) == 0) token.ThrowIfCancellationRequested(); I32(bytes, 32 + 4 * index, value.Tail[index]); }
        return bytes;
    }
    /// <summary>Использует только зафиксированную строгую кодовую страницу и один NUL; ошибки представимости и пределов предшествуют выдаче результата.</summary>
    private static byte[] EncodeTerminated(string value, Encoding? encoding, int maximum)
    {
        if (encoding is null || value.Length > maximum || value.Contains('\0')) throw new UnsupportedDocumentFeaturesException();
        try
        {
            int length = encoding.GetByteCount(value); if (length >= maximum) throw new UnsupportedDocumentFeaturesException();
            var bytes = new byte[length + 1]; _ = encoding.GetBytes(value, bytes.AsSpan(0, length)); return bytes;
        }
        catch (EncoderFallbackException) { throw new UnsupportedDocumentFeaturesException(); }
    }
    private static void I32(Span<byte> bytes, int offset, int value) => BinaryPrimitives.WriteInt32LittleEndian(bytes[offset..], value);
    private static void U32(Span<byte> bytes, int offset, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(bytes[offset..], value);
}
