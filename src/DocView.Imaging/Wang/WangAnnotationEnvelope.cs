using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Text;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Why a Wang/OI tag cannot be treated as a completely inspected supported record envelope.</summary>
/// <remarks>An issue never permits dropping the original payload or reporting the parsed prefix as complete.</remarks>
public enum WangAnnotationEnvelopeIssue
{
    /// <summary>Supported envelope framing, including an empty tag; typed payloads still require separate validation.</summary>
    None,
    /// <summary>The tag ended before its eight-byte prefix.</summary>
    TruncatedHeader,
    /// <summary>The source version/header is not the variant verified in the legacy serializer.</summary>
    UnsupportedHeader,
    /// <summary>The source integer-width variant must remain opaque rather than using a global guessed converter.</summary>
    UnsupportedIntegerWidth,
    /// <summary>The tag ended in a record header.</summary>
    TruncatedRecord,
    /// <summary>A descriptor/data length is negative, empty, or exceeds the remaining owned source bytes.</summary>
    InvalidLength,
    /// <summary>Record kind has no verified framing contract; its suffix remains entirely opaque.</summary>
    UnsupportedRecord,
    /// <summary>A mark-scoped named block precedes any mark.</summary>
    MissingMark,
    /// <summary>The configured metadata-record budget was reached.</summary>
    TooManyRecords
}

/// <summary>One immutable record address inside an owned original annotation tag, without copies of its byte payload.</summary>
/// <remarks>DescriptorSize includes the named descriptor only, excluding its following data. Kind 5 is a mark;
/// kinds 2/6 are document/mark named blocks. MarkOrdinal groups records without inventing an author permission.
/// Unknown named blocks retain their bytes and order; Name is only a bounded ASCII descriptor, never decoded text.</remarks>
public sealed record WangAnnotationBlock(int Kind, int Offset, int Length, int DescriptorSize, string? Name,
    int DataOffset, int DataLength, int? MarkOrdinal);

/// <summary>Bounded immutable Wang/OI binary envelope with byte-identical original passthrough.</summary>
/// <remarks>B12 format adapter used by selected-page annotation inspection and the owned Wang output bridge.
/// It deliberately does not decode font/text/DIB, execute links, infer authorization or rewrite
/// an unsupported variant. Original storage is one private buffer; records hold offsets instead of recursively
/// copying suffixes. A non-None issue retains every original byte and makes the prefix explicitly incomplete.
/// See DIV-083 and document-annotations-assignment.md.</remarks>
public sealed class WangAnnotationEnvelope
{
    /// <summary>One selected-page tag budget; exceeding it is explicit unsupported, never an empty annotation list.</summary>
    public const int MaximumBytes = 16 * 1024 * 1024;
    /// <summary>Maximum retained record descriptors, independent of embedded-image/text payload lengths.</summary>
    public const int MaximumRecords = 4096;
    /// <summary>Header emitted by the audited source serializer; other versions remain opaque.</summary>
    public const uint SupportedHeader = 196612;
    private readonly byte[] original;
    // Identity membership protects borrowed offsets and keeps per-record access O(1), rather than rescanning all marks.
    private readonly HashSet<WangAnnotationBlock> records;
    /// <summary>Complete framing result; None does not claim that typed annotation contents were understood.</summary>
    public WangAnnotationEnvelopeIssue Issue { get; }
    /// <summary>Numeric parser position and the failed bounds rule; never borrowed payload.</summary>
    public WangBoundsDiagnostic? FailureBounds { get; private init; }
    /// <summary>Source prefix value, or null when the prefix is incomplete/absent.</summary>
    public uint? Header { get; }
    /// <summary>Source integer-width marker; only 1 is interpreted by this verified envelope implementation.</summary>
    public uint? IntegerSize { get; }
    /// <summary>Bounded parsed record prefix; consult Issue before treating it as complete.</summary>
    public ImmutableArray<WangAnnotationBlock> Blocks { get; }
    /// <summary>Whole original tag length, including unknown/malformed suffixes.</summary>
    public int OriginalLength => original.Length;
    private WangAnnotationEnvelope(byte[] original, uint? header, uint? integerSize, ImmutableArray<WangAnnotationBlock> blocks,
        WangAnnotationEnvelopeIssue issue)
    {
        this.original = original; Header = header; IntegerSize = integerSize; Blocks = blocks; Issue = issue;
        records = new(blocks, ReferenceEqualityComparer.Instance);
    }

    /// <summary>Copies the input once, then inspects framing without changing/discarding any source byte.</summary>
    /// <remarks>CPU work belongs to the isolated imaging worker. Unsupported tag size throws before allocation;
    /// malformed supported-size data returns an opaque/incomplete envelope suitable only for original passthrough.</remarks>
    public static WangAnnotationEnvelope Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length > MaximumBytes) throw new UnsupportedDocumentFeaturesException();
        return TakeOwnership(bytes.ToArray());
    }

    /// <summary>Transfers a worker-private selected-tag buffer into the immutable envelope without another full-payload copy.</summary>
    /// <remarks>Only native adapters may call this; they relinquish all mutation/ownership of the array. Public
    /// Read retains its defensive copy contract. Size is checked again before parsing any transferred data.</remarks>
    internal static WangAnnotationEnvelope TakeOwnership(byte[] owned)
    {
        ArgumentNullException.ThrowIfNull(owned);
        if (owned.Length > MaximumBytes) throw new UnsupportedDocumentFeaturesException();
        var blocks = ImmutableArray.CreateBuilder<WangAnnotationBlock>();
        if (owned.Length == 0) return new(owned, null, null, [], WangAnnotationEnvelopeIssue.None);
        if (owned.Length < 8) return new(owned, null, null, [], WangAnnotationEnvelopeIssue.TruncatedHeader)
            { FailureBounds = new(0, owned.Length, null, null, null, 0, "EnvelopeHeaderRequires8Bytes") };
        uint header = BinaryPrimitives.ReadUInt32LittleEndian(owned), width = BinaryPrimitives.ReadUInt32LittleEndian(owned.AsSpan(4));
        if (header != SupportedHeader) return new(owned, header, width, [], WangAnnotationEnvelopeIssue.UnsupportedHeader)
            { FailureBounds = new(0, owned.Length, null, null, null, 0, "EnvelopeHeaderVariantUnsupported") };
        if (width != 1) return new(owned, header, width, [], WangAnnotationEnvelopeIssue.UnsupportedIntegerWidth)
            { FailureBounds = new(4, owned.Length - 4, null, null, null, 0, "EnvelopeIntegerWidthRequires1") };
        int offset = 8, mark = -1; var issue = WangAnnotationEnvelopeIssue.None;
        int? lastKind = null, lastDescriptor = null, lastDataLength = null;
        string rule = "None";
        while (offset < owned.Length)
        {
            int remaining = owned.Length - offset;
            lastKind = null; lastDescriptor = null; lastDataLength = null;
            if (blocks.Count >= MaximumRecords) { rule = "ParsedRecordsBelowBudget"; issue = WangAnnotationEnvelopeIssue.TooManyRecords; break; }
            if (remaining < 8) { rule = "RecordHeaderAtLeast8Bytes"; issue = WangAnnotationEnvelopeIssue.TruncatedRecord; break; }
            int kind = BinaryPrimitives.ReadInt32LittleEndian(owned.AsSpan(offset));
            int descriptor = BinaryPrimitives.ReadInt32LittleEndian(owned.AsSpan(offset + 4));
            lastKind = kind; lastDescriptor = descriptor;
            if (descriptor <= 0 || descriptor > remaining - 8) { rule = "DescriptorPositiveAndWithinRemainingMinus8"; issue = WangAnnotationEnvelopeIssue.InvalidLength; break; }
            if (kind is not (2 or 5 or 6)) { rule = "RecordKind2Or5Or6"; issue = WangAnnotationEnvelopeIssue.UnsupportedRecord; break; }
            if (kind == 5)
            {
                mark++; blocks.Add(new(kind, offset, 8 + descriptor, descriptor, null, offset + 8, descriptor, mark));
                offset += 8 + descriptor; continue;
            }
            if (descriptor < 12) { rule = "NamedDescriptorAtLeast12Bytes"; issue = WangAnnotationEnvelopeIssue.InvalidLength; break; }
            if (kind == 6 && mark < 0) { rule = "MarkRecordBeforeMarkNamedBlock"; issue = WangAnnotationEnvelopeIssue.MissingMark; break; }
            int length = BinaryPrimitives.ReadInt32LittleEndian(owned.AsSpan(offset + 16));
            lastDataLength = length;
            if (length < 0 || length > remaining - 8 - descriptor) { rule = "DataNonnegativeAndWithinRemainingMinus8MinusDescriptor"; issue = WangAnnotationEnvelopeIssue.InvalidLength; break; }
            int recordLength = 8 + descriptor + length;
            string? name = AsciiName(owned.AsSpan(offset + 8, 8));
            blocks.Add(new(kind, offset, recordLength, descriptor, name, offset + 8 + descriptor, length, kind == 6 ? mark : null));
            offset += recordLength;
        }
        return new(owned, header, width, blocks.ToImmutable(), issue)
        { FailureBounds = issue == WangAnnotationEnvelopeIssue.None ? null : new(offset, owned.Length - offset,
            lastKind, lastDescriptor, lastDataLength, blocks.Count, rule) };
    }

    /// <summary>Borrows a record payload from the immutable original buffer; the caller must not mutate underlying storage.</summary>
    /// <remarks>Only records issued by this envelope are accepted. The memory remains owned/alive with this envelope;
    /// it may contain document/annotation data and must never enter logs or a desktop/web callback.</remarks>
    public ReadOnlyMemory<byte> BorrowPayload(WangAnnotationBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (!records.Contains(block)) throw new ArgumentException("Annotation record belongs to another envelope.", nameof(block));
        return original.AsMemory(block.DataOffset, block.DataLength);
    }

    /// <summary>Borrows an exact original record, including descriptors/reserved bytes, for ordered lossless rewriting.</summary>
    /// <remarks>Only this envelope's record identities are accepted. Storage remains owned by the envelope;
    /// callers must not mutate it or log annotation contents. Used by the typed Wang codec.</remarks>
    public ReadOnlyMemory<byte> BorrowRecord(WangAnnotationBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);
        if (!records.Contains(block)) throw new ArgumentException("Annotation record belongs to another envelope.", nameof(block));
        return original.AsMemory(block.Offset, block.Length);
    }

    /// <summary>Copies the exact original tag for a caller-owned output buffer, including opaque/malformed suffixes.</summary>
    public byte[] CopyOriginal() => original.ToArray();
    /// <summary>Borrows only the original prefix for a verified targeted rewrite; storage remains owned by this envelope.</summary>
    internal ReadOnlyMemory<byte> BorrowPrefix() => original.AsMemory(0, Math.Min(8, original.Length));

    /// <summary>Writes the exact whole original tag, including unsupported/malformed data, without serializing mutable models.</summary>
    /// <remarks>Caller owns destination and returned task. No stream is disposed here; cancellation may leave a partial
    /// destination, which its output owner must discard. Fixed 64 KiB writes bound each asynchronous operation.
    /// This preserves bytes only and does not authorize keep/burn/remove or a geometry-changing conversion.</remarks>
    public async Task WriteOriginalAsync(Stream destination, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(destination); token.ThrowIfCancellationRequested();
        for (int offset = 0; offset < original.Length; offset += 64 * 1024)
        {
            int length = Math.Min(64 * 1024, original.Length - offset);
            await destination.WriteAsync(original.AsMemory(offset, length), token).ConfigureAwait(false);
        }
    }
    /// <summary>Decodes only printable ASCII descriptor names; binary/unrecognized names keep their original bytes.</summary>
    private static string? AsciiName(ReadOnlySpan<byte> source)
    {
        int length = source.IndexOf((byte)0); if (length < 0) length = source.Length;
        var name = source[..length];
        foreach (byte value in name) if (value is < 32 or > 126) return null;
        return Encoding.ASCII.GetString(name);
    }
}
