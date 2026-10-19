using System.Text;

namespace DocView.Imaging;

/// <summary>Явное создание новых отметок тем же адресным средством записи с единственным буфером.</summary>
public static partial class WangAnnotationValueWriter
{
    /// <summary>Формирует только поддерживаемые новые группы записей, учитывая общие байты и описания до выделения каждой записи.</summary>
    private static List<byte[]> CompileNewRecords(IReadOnlyList<WangNewAnnotationMark> marks, Encoding? encoding,
        ref long total, ref int count, CancellationToken token)
    {
        var records = new List<byte[]>();
        foreach (var mark in marks)
        {
            token.ThrowIfCancellationRequested(); ValidateNew(mark);
            var value = mark.Attributes;
            byte[] attributes = new byte[164]; U32(attributes, 0, value.Kind); WriteAttributes(attributes, value);
            U32(attributes, 40, value.Reserved1); U32(attributes, 44, value.Reserved2);
            U32(attributes, 108, value.Reserved3); U32(attributes, 120, value.Reserved4);
            for (int index = 0; index < 10; index++) I32(attributes, 124 + 4 * index, value.ReservedTail[index]);
            EncodeTerminated(value.Font.Face!, encoding, 32).CopyTo(attributes.AsSpan(76));
            records.Add(NewRecord(5, null, attributes, ref total, ref count));
            if (mark.Text is { } text) records.Add(NewRecord(6, "OiAnText", Text(text, encoding), ref total, ref count));
            if (mark.Rotation is { } rotation) records.Add(NewRecord(6, "OiAnoDat", Rotation(rotation, token), ref total, ref count));
            records.Add(NewRecord(6, "OiGroup", EncodeTerminated(mark.Group, encoding, WangAnnotationValueReader.MaximumLabelBytes), ref total, ref count));
            records.Add(NewRecord(6, "OiIndex", EncodeTerminated(mark.Index, encoding, WangAnnotationValueReader.MaximumLabelBytes), ref total, ref count));
        }
        return records;
    }

    /// <summary>Отклоняет выдуманные непрозрачные ресурсы и ресурсы новых изображений и неверные атрибуты до построения выходной записи.</summary>
    private static void ValidateNew(WangNewAnnotationMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark); ArgumentNullException.ThrowIfNull(mark.Attributes);
        ArgumentNullException.ThrowIfNull(mark.Group); ArgumentNullException.ThrowIfNull(mark.Index);
        var value = mark.Attributes; var font = value.Font;
        if (value.Kind is not (5 or 6 or 7 or 10) || value.Bounds.Right <= value.Bounds.Left || value.Bounds.Bottom <= value.Bounds.Top ||
            value.UnixSeconds <= 0 || value.Highlighting is not (0 or 1) || value.Transparent is not (0 or 1) || value.Visible is not (0 or 1) ||
            value.Reserved1 != 0 || value.Reserved2 != 0 || value.Reserved3 != 0 || value.Reserved4 != 1046591 ||
            value.ReservedTail.IsDefault || value.ReservedTail.Length != 10 || value.ReservedTail.Any(item => item != 0) ||
            font is null || font.Face is null || font.Weight is < 0 or > 1000 || font.Italic > 1 || font.Underline > 1 || font.Strikeout > 1)
            throw new UnsupportedDocumentFeaturesException();
        if (value.Kind is 7 or 10)
        {
            if (font.Height is <= 0 or > 4096 || string.IsNullOrEmpty(font.Face) || mark.Text is not { Value: not null } text ||
                text.Orientation is not (0 or 900 or 1800 or 2700) || text.Reserved is not (0 or 1000) || !text.Tail.IsEmpty || mark.Rotation is null)
                throw new UnsupportedDocumentFeaturesException();
        }
        else if (mark.Text is not null || mark.Rotation is not null) throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Владеет одной канонической 32-битной записью; имена — постоянные значения кодека, а не произвольные описания содержимого и путей.</summary>
    private static byte[] NewRecord(int kind, string? name, byte[] payload, ref long total, ref int count)
    {
        int prefix = kind == 5 ? 8 : 20;
        long next = total + prefix + payload.Length;
        if (count >= WangAnnotationEnvelope.MaximumRecords || next > WangAnnotationEnvelope.MaximumBytes)
            throw new UnsupportedDocumentFeaturesException();
        var record = new byte[prefix + payload.Length]; I32(record, 0, kind); I32(record, 4, kind == 5 ? payload.Length : 12);
        if (kind != 5) { _ = Encoding.ASCII.GetBytes(name!, record.AsSpan(8, 8)); I32(record, 16, payload.Length); }
        payload.CopyTo(record.AsSpan(prefix)); total = next; count++; return record;
    }
}
