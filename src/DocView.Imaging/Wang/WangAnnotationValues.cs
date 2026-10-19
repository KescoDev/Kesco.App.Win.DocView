using System.Collections.Immutable;

namespace DocView.Imaging;

/// <summary>Постоянная проблема типизированной проверки; текст, имена файлов и шрифтов и содержимое аннотаций не журналируются.</summary>
public enum WangAnnotationValueIssue
{
    /// <summary>Неизвестная и неполная оболочка не считается полностью проверенным набором аннотаций.</summary>
    IncompleteEnvelope,
    /// <summary>Атрибуты отметки не соответствуют проверенному варианту на 164 байта.</summary>
    UnsupportedAttributes,
    /// <summary>Исходный вид отметки не имеет проверенного смыслового сопоставления.</summary>
    UnsupportedMarkKind,
    /// <summary>Явная поддерживаемая кодовая страница не передана либо байты нельзя строго декодировать.</summary>
    UnsupportedEncoding,
    /// <summary>Известный именованный блок имеет неверные или чрезмерные границы и количества.</summary>
    InvalidPayload,
    /// <summary>Повторные известные поля сохраняются, но не могут быть однозначно перезаписаны.</summary>
    DuplicateField,
    /// <summary>Неизвестные именованные данные сохраняются исходными и не позволяют утверждать полную точность преобразования и отрисовки.</summary>
    UnknownNamedBlock
}

/// <summary>Исходные конечные координаты FULLSIZE; концы линий могут иметь обратный порядок и совпадать.</summary>
/// <remarks>Not a Domain crop rectangle: normalizing here would lose line direction. No transform has been applied.</remarks>
public readonly record struct WangMarkBounds(int Left, int Top, int Right, int Bottom);
/// <summary>Исходная целочисленная точка относительно левых верхних координат FULLSIZE отметки.</summary>
public readonly record struct WangMarkPoint(int X, int Y);
/// <summary>Проверенные поля шрифта формата с явно декодированным именем и сохранёнными байтовыми признаками.</summary>
/// <remarks>Never creates a GDI/WPF font or infers an available typeface. Null Face means decoding was unavailable.</remarks>
public sealed record WangMarkFont(int Height, int Width, int Escapement, int Orientation, int Weight,
    byte Italic, byte Underline, byte Strikeout, byte Charset, byte OutPrecision, byte ClipPrecision,
    byte Quality, byte PitchAndFamily, string? Face);
/// <summary>Скалярная трактовка проверенной записи OIAN_MARK_ATTRIBUTES без потерь.</summary>
/// <remarks>Colors are packed little-endian BGRA, BOOLs retain raw nonzero values, time is signed 32-bit Unix
/// seconds, and reserved values are preserved. Reading these facts grants no mutation or author permission.</remarks>
public sealed record WangMarkAttributes(uint Kind, WangMarkBounds Bounds, uint PrimaryColor, uint SecondaryColor,
    int Highlighting, int Transparent, uint LineWidth, uint Reserved1, uint Reserved2, WangMarkFont Font,
    uint Reserved3, int UnixSeconds, int Visible, uint Reserved4, ImmutableArray<int> ReservedTail);
/// <summary>Исходные текстовые поля без изменения модели источника и увеличения конечного NUL.</summary>
/// <remarks>Tail borrows unknown bytes after the declared text; its lifetime is the owning envelope. Null Value
/// means explicit decoding failed, not an empty note. Source text must never enter logs or web callbacks.</remarks>
public sealed record WangMarkText(int Orientation, uint Reserved, uint CreationScale, string? Value, ReadOnlyMemory<byte> Tail);
/// <summary>Проверенные относительные точки и объявленная ёмкость; исходными буферами владеет оболочка.</summary>
public sealed record WangMarkPoints(int Capacity, ImmutableArray<WangMarkPoint> Values);
/// <summary>Исходные сведения поворота и плотности изображения и текста OI, а не физическое преобразование редактирования страницы.</summary>
public sealed record WangMarkRotation(int Rotation, int Scale, int HorizontalResolution, int VerticalResolution,
    int OriginalHorizontalResolution, int OriginalVerticalResolution, int Reserved1, int Reserved2, ImmutableArray<int> Tail);
/// <summary>Одна исходная отметка и её упорядоченные заимствованные записи; неизвестные блоки не удаляются скрыто.</summary>
/// <remarks>Ordinal is local to this exact envelope, not a business ID. Embedded image/link/filename bytes remain
/// inert records; future native adapters must separately validate rendering/output capability and ownership.</remarks>
public sealed record WangAnnotationMark(int Ordinal, WangAnnotationBlock AttributeRecord, WangMarkAttributes? Attributes,
    string? Group, string? Index, WangMarkText? Text, WangMarkPoints? Points, WangMarkRotation? Rotation,
    ImmutableArray<WangAnnotationBlock> NamedRecords, ImmutableArray<WangAnnotationValueIssue> Issues);
/// <summary>Собственная исходная оболочка и ограниченные типизированные метаданные; системным битмапом, потоком, правами и средством отрисовки не владеет.</summary>
/// <remarks>Typed inspection and binary framing do not prove that all mark kinds can be drawn or converted.
/// Original passthrough remains possible even when Issues/mark Issues prevent a targeted rewrite.</remarks>
public sealed record WangAnnotationValues(WangAnnotationEnvelope Original, int SourceCodePage, string? Group, string? Index,
    ImmutableArray<WangAnnotationBlock> DocumentRecords, ImmutableArray<WangAnnotationMark> Marks,
    ImmutableArray<WangAnnotationValueIssue> Issues)
{
    /// <summary>Запрошенный профиль UTF-8 не прошёл строгое декодирование, тег повторно прочитан как Windows-1251.</summary>
    public bool UsedEncodingFallback { get; init; }
}
/// <summary>Явная замена выбранных известных полей; null оставляет исходное поле неизменным.</summary>
/// <remarks>Codec is not an authorization mechanism. Application must approve the operation and keep view
/// visibility separate from output/removal. Payload resource replacement belongs to a separately owned adapter.</remarks>
public sealed record WangAnnotationPatch(WangMarkAttributes? Attributes = null, WangMarkText? Text = null,
    WangMarkPoints? Points = null, WangMarkRotation? Rotation = null, string? Group = null, string? Index = null);

/// <summary>Явные новые поддерживаемые записи отметки, независимые от изменения исходных записей и видимости просмотрщика.</summary>
/// <remarks>Used by the owned TIFF output adapter after Application authorization. Attributes contain the
/// caller-captured first-save Unix seconds; the codec never reads a clock. Only marker/frame/text/note are
/// constructible, with strict explicit source encoding. No DIB/link/filename resources are synthesized.
/// Group/index are private display labels, not permissions, and cannot enter operational logs.</remarks>
public sealed record WangNewAnnotationMark(WangMarkAttributes Attributes, string Group, string Index,
    WangMarkText? Text = null, WangMarkRotation? Rotation = null);
