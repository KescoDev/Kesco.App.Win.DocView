using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;

namespace DocView.Imaging;

/// <summary>Worker-only bounded interpretation of verified Wang attributes and named payloads.</summary>
/// <remarks>Caller supplies the captured source Windows codepage explicitly. No process-default encoding,
/// Marshal, recursive suffix copying, external file/URL opening or rendering occurs here. Original bytes and
/// unknown records stay in the envelope; issues are metadata, never permission to discard source content.
/// Caller owns the synchronous CPU work and cancellation; invoke outside the desktop UI context.</remarks>
public static class WangAnnotationValueReader
{
    /// <summary>Verified legacy OIAN_MARK_ATTRIBUTES byte count.</summary>
    public const int AttributeBytes = 164;
    /// <summary>Source fixed text buffer includes its terminal NUL; length is bytes, not UTF-16 characters.</summary>
    public const int MaximumTextBytes = 64000;
    /// <summary>Technical label budget; oversized values remain opaque instead of being truncated.</summary>
    public const int MaximumLabelBytes = 4096;
    /// <summary>Bounded typed point materialization per mark; original over-budget bytes remain available.</summary>
    public const int MaximumPoints = 65536;

    /// <summary>Reads ordered metadata without altering or dropping the envelope or any source mark.</summary>
    public static WangAnnotationValues Read(WangAnnotationEnvelope original, int sourceCodePage, CancellationToken token = default)
    {
        var values = ReadCore(original, sourceCodePage, token);
        // User-selected compatibility policy: strict UTF-8 first, then Windows-1251 only on a text decoding failure.
        // Re-read the entire tag with one encoding so rendering and subsequent targeted edits stay consistent.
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
                // Legacy ignores OiAnoDat for a rectangular marker. Preserve its bytes in Records;
                // interpreting this payload as rotation would change the legacy marker geometry.
                case "OiAnoDat" when mark.Attributes?.Kind is 6:
                    break;
                // Resource bytes stay inert in their original record. A renderer must separately inspect capability.
                case "OiDIB": case "OiFilNam": break;
                default: mark.Issues.Add(WangAnnotationValueIssue.UnknownNamedBlock); break;
            }
        }
        if (mark is not null) marks.Add(mark.Complete());
        return new(original, sourceCodePage, group, index, documentRecords.ToImmutable(), marks.ToImmutable(), documentIssues.Distinct().ToImmutableArray());
    }

    /// <summary>Creates strict explicit source encodings locally; does not mutate global encoding-provider registration.</summary>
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
    /// <summary>Checks fixed offsets once; zero/negative timestamps never shift subsequent fields.</summary>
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
    /// <summary>Retains source text tail separately; declared byte lengths never index outside the checked payload.</summary>
    private static WangMarkText? Text(ReadOnlyMemory<byte> bytes, Encoding? encoding, List<WangAnnotationValueIssue> issues)
    {
        var data = bytes.Span;
        if (data.Length < 16) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        uint length = U32(data, 12);
        if (length > MaximumTextBytes || length > data.Length - 16) { issues.Add(WangAnnotationValueIssue.InvalidPayload); return null; }
        string? value = Decode(data.Slice(16, (int)length), encoding, issues)?.TrimEnd('\0');
        return new(I32(data, 0), U32(data, 4), U32(data, 8), value, bytes[(16 + (int)length)..]);
    }
    /// <summary>Rejects contradictory declared point counts instead of inventing missing geometry or copying suffixes.</summary>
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
    /// <summary>Reads OI rotation/density including reserved tail; it never applies the transform while parsing.</summary>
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
    /// <summary>Strictly decodes only the explicit source profile; empty fields need no guessed encoding.</summary>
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
    /// <summary>One read-call accumulator; never escapes before becoming immutable source metadata.</summary>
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
