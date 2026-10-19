using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace DocView.Imaging;

/// <summary>Ограниченная трактовка проверенных атрибутов Wang и именованных данных только рабочего процесса.</summary>
/// <remarks>Caller supplies the captured source Windows codepage explicitly. No process-default encoding,
/// Marshal, recursive suffix copying, external file/URL opening or rendering occurs here. Original bytes and
/// unknown records stay in the envelope; issues are metadata, never permission to discard source content.
/// Caller owns the synchronous CPU work and cancellation; invoke outside the desktop UI context.</remarks>
public static class WangAnnotationValueReader
{
    /// <summary>Проверенное прежнее число байтов OIAN_MARK_ATTRIBUTES.</summary>
    public const int AttributeBytes = 164;
    /// <summary>Исходный текстовый буфер постоянного размера включает конечный NUL; длина измеряется в байтах, а не символах UTF-16.</summary>
    public const int MaximumTextBytes = 64000;
    /// <summary>Технический предел подписей; чрезмерные значения остаются неразобранными, а не обрезаются.</summary>
    public const int MaximumLabelBytes = 4096;
    /// <summary>Ограниченное создание типизированных точек отметки; исходные байты сверх предела остаются доступными.</summary>
    public const int MaximumPoints = 65536;

    /// <summary>Читает упорядоченные метаданные без изменения и отбрасывания оболочки и исходных отметок.</summary>
    public static WangAnnotationValues Read(WangAnnotationEnvelope original, int sourceCodePage, CancellationToken token = default)
    {
        var values = ReadCore(original, sourceCodePage, token);
        // Правило совместимости пользователя: сначала строгий UTF-8, затем Windows-1251 только при ошибке декодирования текста.
        // Повторно читаем весь тег в одной кодировке для согласованности отрисовки и последующих целевых изменений.
        if (sourceCodePage == 65001 && original.Issue == WangAnnotationEnvelopeIssue.None &&
            (values.Issues.Contains(WangAnnotationValueIssue.UnsupportedEncoding) ||
             values.Marks.Any(mark => mark.Issues.Contains(WangAnnotationValueIssue.UnsupportedEncoding))))
            return ReadCore(original, 1251, token) with { UsedEncodingFallback = true };
        return values;
    }

    private static WangAnnotationValues ReadCore(WangAnnotationEnvelope original, int sourceCodePage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(original); token.ThrowIfCancellationRequested();
        var documentIssues = new List<WangAnnotationValueIssue>(); var documentRecords = ImmutableArray.CreateBuilder<WangAnnotationBlock>();
        var marks = ImmutableArray.CreateBuilder<WangAnnotationMark>(); var encoding = EncodingFor(sourceCodePage);
        if (original.Issue != WangAnnotationEnvelopeIssue.None)
            return new(original, sourceCodePage, null, null, [], [], [WangAnnotationValueIssue.IncompleteEnvelope]);
        string? group = null, index = null; var documentNames = new HashSet<string>(); MarkBuilder? mark = null;
        foreach (var block in original.Blocks)
        {
            token.ThrowIfCancellationRequested(); var bytes = original.BorrowPayload(block);
            if (block.Kind == 5)
            {
                if (mark is not null) marks.Add(mark.Complete());
                mark = new(block); mark.Attributes = Attributes(bytes.Span, encoding, mark.Issues);
                continue;
            }
            if (block.Kind == 2)
            {
                documentRecords.Add(block);
                if (block.Name is "OiGroup" or "OiIndex")
                {
                    if (!documentNames.Add(block.Name)) documentIssues.Add(WangAnnotationValueIssue.DuplicateField);
                    string? value = Label(bytes.Span, encoding, documentIssues);
                    if (block.Name == "OiGroup") group = value; else index = value;
                }
                else documentIssues.Add(WangAnnotationValueIssue.UnknownNamedBlock);
                continue;
            }
            if (mark is null) throw new InvalidDataException("Verified annotation envelope has no current mark.");
            mark.Records.Add(block);
            if (block.Name is null) { mark.Issues.Add(WangAnnotationValueIssue.UnknownNamedBlock); continue; }
            if (!mark.Names.Add(block.Name)) mark.Issues.Add(WangAnnotationValueIssue.DuplicateField);
            switch (block.Name)
            {
                case "OiGroup": mark.Group = Label(bytes.Span, encoding, mark.Issues); break;
                case "OiIndex": mark.Index = Label(bytes.Span, encoding, mark.Issues); break;
                case "OiAnText": mark.Text = Text(bytes, encoding, mark.Issues); break;
                case "OiAnoDat" when mark.Attributes?.Kind is 3 or 4:
                    mark.Points = Points(bytes.Span, mark.Issues, token); break;
                case "OiAnoDat" when mark.Attributes?.Kind is 1 or 2 or 7 or 10 or 12:
                    mark.Rotation = Rotation(bytes.Span, mark.Issues, token); break;
                // Прежняя система игнорирует OiAnoDat прямоугольного маркера. Сохраняем его байты в Records;
                // толкование этого содержимого как поворота изменило бы прежнюю геометрию маркера.
                case "OiAnoDat" when mark.Attributes?.Kind is 6:
                    break;
                // Байты ресурсов остаются неисполняемыми в исходной записи. Модуль отрисовки должен отдельно проверить поддержку.
                case "OiDIB": case "OiFilNam": break;
                default: mark.Issues.Add(WangAnnotationValueIssue.UnknownNamedBlock); break;
            }
        }
        if (mark is not null) marks.Add(mark.Complete());
        return new(original, sourceCodePage, group, index, documentRecords.ToImmutable(), marks.ToImmutable(), documentIssues.Distinct().ToImmutableArray());
    }

    /// <summary>Локально создаёт строгие явные исходные кодировки без изменения общей регистрации поставщиков кодировок.</summary>
    internal static Encoding? EncodingFor(int codePage)
    {
        if (codePage <= 0) return null;
        if (codePage == 65001) return new UTF8Encoding(false, true);
        Encoding? source;
        try { source = CodePagesEncodingProvider.Instance.GetEncoding(codePage); }
        catch (ArgumentException) { return null; }
        if (source is null) return null;
        var encoding = (Encoding)source.Clone(); encoding.DecoderFallback = DecoderFallback.ExceptionFallback;
        encoding.EncoderFallback = EncoderFallback.ExceptionFallback; return encoding;
    }
    internal static bool HasDecodingFailure(ReadOnlySpan<byte> bytes, int sourceCodePage)
    {
        if (bytes.IsEmpty || bytes.Length > MaximumLabelBytes) return false;
        var encoding = EncodingFor(sourceCodePage); if (encoding is null) return true;
        try { _ = encoding.GetCharCount(bytes); return false; }
        catch (DecoderFallbackException) { return true; }
    }
    /// <summary>Однократно проверяет постоянные смещения; нулевые и отрицательные даты не сдвигают последующие поля.</summary>
    private static WangMarkAttributes? Attributes(ReadOnlySpan<byte> data, Encoding? encoding, List<WangAnnotationValueIssue> issues)
    {
        if (data.Length != AttributeBytes) { issues.Add(WangAnnotationValueIssue.UnsupportedAttributes); return null; }
        uint kind = U32(data, 0); if (!KnownKind(kind)) issues.Add(WangAnnotationValueIssue.UnsupportedMarkKind);
        var font = data.Slice(48, 60); int length = font[28..].IndexOf((byte)0); if (length < 0) length = 32;
        string? face = Decode(font.Slice(28, length), encoding, issues);
        var parsedFont = new WangMarkFont(I32(font, 0), I32(font, 4), I32(font, 8), I32(font, 12), I32(font, 16),
            font[20], font[21], font[22], font[23], font[24], font[25], font[26], font[27], face);
        var reserved = ImmutableArray.CreateBuilder<int>(10);
        for (int offset = 124; offset < AttributeBytes; offset += 4) reserved.Add(I32(data, offset));
        return new(kind, new(I32(data, 4), I32(data, 8), I32(data, 12), I32(data, 16)), U32(data, 20), U32(data, 24),
            I32(data, 28), I32(data, 32), U32(data, 36), U32(data, 40), U32(data, 44), parsedFont,
            U32(data, 108), I32(data, 112), I32(data, 116), U32(data, 120), reserved.ToImmutable());
    }
    /// <summary>Отдельно сохраняет окончание исходного текста; объявленные длины байтов не выходят за проверенные данные.</summary>
    private static WangMarkText? Text(ReadOnlyMemory<byte> bytes, Encoding? encoding, List<WangAnnotationValueIssue> issues)
    {
        var data = bytes.Span;
        if (data.Length < 16) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        uint length = U32(data, 12);
        if (length > MaximumTextBytes || length > data.Length - 16) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        string? value = Decode(data.Slice(16, (int)length), encoding, issues)?.TrimEnd('\0');
        return new(I32(data, 0), U32(data, 4), U32(data, 8), value, bytes[(16 + (int)length)..]);
    }
    /// <summary>Отклоняет противоречивое объявленное число точек вместо выдумывания геометрии и копирования окончаний.</summary>
    private static WangMarkPoints? Points(ReadOnlySpan<byte> data, List<WangAnnotationValueIssue> issues, CancellationToken token)
    {
        if (data.Length < 8 || (data.Length - 8) % 8 != 0) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        int capacity = I32(data, 0), count = I32(data, 4);
        if (count < 0 || count > MaximumPoints || capacity != count || count != (data.Length - 8) / 8)
        { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        var points = ImmutableArray.CreateBuilder<WangMarkPoint>(count);
        for (int i = 0; i < count; i++)
        {
            if ((i & 255) == 0) token.ThrowIfCancellationRequested();
            points.Add(new(I32(data, 8 + i * 8), I32(data, 12 + i * 8)));
        }
        return new(capacity, points.ToImmutable());
    }
    /// <summary>Читает поворот и плотность OI, включая зарезервированное окончание; при разборе преобразование не применяет.</summary>
    private static WangMarkRotation? Rotation(ReadOnlySpan<byte> data, List<WangAnnotationValueIssue> issues, CancellationToken token)
    {
        if (data.Length < 32 || data.Length % 4 != 0 || I32(data, 0) is < 1 or > 8)
        { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        var tail = ImmutableArray.CreateBuilder<int>((data.Length - 32) / 4);
        for (int offset = 32; offset < data.Length; offset += 4)
        { if ((offset & 1023) == 0) token.ThrowIfCancellationRequested(); tail.Add(I32(data, offset)); }
        return new(I32(data, 0), I32(data, 4), I32(data, 8), I32(data, 12), I32(data, 16), I32(data, 20), I32(data, 24), I32(data, 28), tail.ToImmutable());
    }
    private static string? Label(ReadOnlySpan<byte> bytes, Encoding? encoding, List<WangAnnotationValueIssue> issues)
    {
        if (bytes.Length > MaximumLabelBytes) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        return Decode(bytes, encoding, issues)?.TrimEnd('\0');
    }
    /// <summary>Строго декодирует только явный исходный профиль; пустым полям не нужна угаданная кодировка.</summary>
    private static string? Decode(ReadOnlySpan<byte> data, Encoding? encoding, List<WangAnnotationValueIssue> issues)
    {
        if (data.IsEmpty) return "";
        if (encoding is null) { issues.Add(WangAnnotationValueIssue.UnsupportedEncoding); return null; }
        try { return encoding.GetString(data); }
        catch (DecoderFallbackException) { issues.Add(WangAnnotationValueIssue.UnsupportedEncoding); return null; }
    }
    internal static bool KnownKind(uint kind) => kind is >= 1 and <= 10 or 12 or 13;
    private static int I32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    private static uint U32(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
    /// <summary>Накопитель одного чтения; не передаётся наружу до превращения в неизменные исходные метаданные.</summary>
    private sealed class MarkBuilder(WangAnnotationBlock attributes)
    {
        internal WangMarkAttributes? Attributes;
        internal string? Group, Index;
        internal WangMarkText? Text;
        internal WangMarkPoints? Points;
        internal WangMarkRotation? Rotation;
        internal readonly List<WangAnnotationValueIssue> Issues = [];
        internal readonly HashSet<string> Names = [];
        internal readonly ImmutableArray<WangAnnotationBlock>.Builder Records = ImmutableArray.CreateBuilder<WangAnnotationBlock>();
        internal WangAnnotationMark Complete() => new(attributes.MarkOrdinal!.Value, attributes, Attributes, Group, Index, Text, Points,
            Rotation, Records.ToImmutable(), Issues.Distinct().ToImmutableArray());
    }
}
