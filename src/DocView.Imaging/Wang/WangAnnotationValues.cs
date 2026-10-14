using System.Collections.Immutable;

namespace DocView.Imaging;

/// <summary>Stable typed-inspection issue; no text, filenames, font names or annotation contents are logged.</summary>
public enum WangAnnotationValueIssue
{
    /// <summary>Unknown/incomplete envelope cannot be described as a fully inspected annotation collection.</summary>
    IncompleteEnvelope,
    /// <summary>Mark attributes are not the verified 164-byte variant.</summary>
    UnsupportedAttributes,
    /// <summary>Source mark kind has no verified semantic mapping.</summary>
    UnsupportedMarkKind,
    /// <summary>No explicit supported source codepage was supplied, or bytes cannot be decoded strictly.</summary>
    UnsupportedEncoding,
    /// <summary>A known named block has invalid or over-budget bounds/counts.</summary>
    InvalidPayload,
    /// <summary>Repeated known fields are preserved but cannot be rewritten unambiguously.</summary>
    DuplicateField,
    /// <summary>Unknown named data stays original and prevents claiming full transform/render fidelity.</summary>
    UnknownNamedBlock
}

/// <summary>Original FULLSIZE endpoint coordinates; line endpoints can be reversed or degenerate.</summary>
/// <remarks>Not a Domain crop rectangle: normalizing here would lose line direction. No transform has been applied.</remarks>
public readonly record struct WangMarkBounds(int Left, int Top, int Right, int Bottom);
/// <summary>Original integer point relative to the mark's upper-left FULLSIZE coordinates.</summary>
public readonly record struct WangMarkPoint(int X, int Y);
/// <summary>Verified native font fields, with explicit decoded face name and preserved byte flags.</summary>
/// <remarks>Never creates a GDI/WPF font or infers an available typeface. Null Face means decoding was unavailable.</remarks>
public sealed record WangMarkFont(int Height, int Width, int Escapement, int Orientation, int Weight,
    byte Italic, byte Underline, byte Strikeout, byte Charset, byte OutPrecision, byte ClipPrecision,
    byte Quality, byte PitchAndFamily, string? Face);
/// <summary>Lossless scalar interpretation of a verified OIAN_MARK_ATTRIBUTES record.</summary>
/// <remarks>Colors are packed little-endian BGRA, BOOLs retain raw nonzero values, time is signed 32-bit Unix
/// seconds, and reserved values are preserved. Reading these facts grants no mutation or author permission.</remarks>
public sealed record WangMarkAttributes(uint Kind, WangMarkBounds Bounds, uint PrimaryColor, uint SecondaryColor,
    int Highlighting, int Transparent, uint LineWidth, uint Reserved1, uint Reserved2, WangMarkFont Font,
    uint Reserved3, int UnixSeconds, int Visible, uint Reserved4, ImmutableArray<int> ReservedTail);
/// <summary>Source text fields without source-model mutation or terminal-NUL growth.</summary>
/// <remarks>Tail borrows unknown bytes after the declared text; its lifetime is the owning envelope. Null Value
/// means explicit decoding failed, not an empty note. Source text must never enter logs or web callbacks.</remarks>
public sealed record WangMarkText(int Orientation, uint Reserved, uint CreationScale, string? Value, ReadOnlyMemory<byte> Tail);
/// <summary>Checked relative points and declared capacity; native buffers remain owned by the envelope.</summary>
public sealed record WangMarkPoints(int Capacity, ImmutableArray<WangMarkPoint> Values);
/// <summary>Original OI image/text rotation/density facts, not the page's physical editing transform.</summary>
public sealed record WangMarkRotation(int Rotation, int Scale, int HorizontalResolution, int VerticalResolution,
    int OriginalHorizontalResolution, int OriginalVerticalResolution, int Reserved1, int Reserved2, ImmutableArray<int> Tail);
/// <summary>One source mark and its ordered borrowed records; unknown blocks are never silently deleted.</summary>
/// <remarks>Ordinal is local to this exact envelope, not a business ID. Embedded image/link/filename bytes remain
/// inert records; future native adapters must separately validate rendering/output capability and ownership.</remarks>
public sealed record WangAnnotationMark(int Ordinal, WangAnnotationBlock AttributeRecord, WangMarkAttributes? Attributes,
    string? Group, string? Index, WangMarkText? Text, WangMarkPoints? Points, WangMarkRotation? Rotation,
    ImmutableArray<WangAnnotationBlock> NamedRecords, ImmutableArray<WangAnnotationValueIssue> Issues);
/// <summary>Owned original envelope plus bounded typed metadata; no native bitmap, stream, permission or renderer is owned.</summary>
/// <remarks>Typed inspection and binary framing do not prove that all mark kinds can be drawn or converted.
/// Original passthrough remains possible even when Issues/mark Issues prevent a targeted rewrite.</remarks>
public sealed record WangAnnotationValues(WangAnnotationEnvelope Original, int SourceCodePage, string? Group, string? Index,
    ImmutableArray<WangAnnotationBlock> DocumentRecords, ImmutableArray<WangAnnotationMark> Marks,
    ImmutableArray<WangAnnotationValueIssue> Issues)
{
    /// <summary>The requested UTF-8 profile failed strict text decoding and this tag was re-read as Windows-1251.</summary>
    public bool UsedEncodingFallback { get; init; }
}
/// <summary>Explicit replacement of selected known fields; null means leave that original field unchanged.</summary>
/// <remarks>Codec is not an authorization mechanism. Application must approve the operation and keep view
/// visibility separate from output/removal. Payload resource replacement belongs to a separately owned adapter.</remarks>
public sealed record WangAnnotationPatch(WangMarkAttributes? Attributes = null, WangMarkText? Text = null,
    WangMarkPoints? Points = null, WangMarkRotation? Rotation = null, string? Group = null, string? Index = null);

/// <summary>Explicit new supported mark records, independent of any original-record patch or viewer visibility.</summary>
/// <remarks>Used by the owned TIFF output adapter after Application authorization. Attributes contain the
/// caller-captured first-save Unix seconds; the codec never reads a clock. Only marker/frame/text/note are
/// constructible, with strict explicit source encoding. No DIB/link/filename resources are synthesized.
/// Group/index are private display labels, not permissions, and cannot enter operational logs.</remarks>
public sealed record WangNewAnnotationMark(WangMarkAttributes Attributes, string Group, string Index,
    WangMarkText? Text = null, WangMarkRotation? Rotation = null);
