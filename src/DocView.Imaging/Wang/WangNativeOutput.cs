using System.Collections.Immutable;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Преобразование зафиксированных метаданных создания в адресные правки Wang и новые записи только рабочего процесса; не средство отрисовки и не источник прав.</summary>
/// <remarks>Used by the TIFF writer under sealed source ownership. Untouched raster and unrelated records
/// remain original. Keep edits require original orientation=1; verified physical transforms are composed
/// into the same bounded patch assembly by WangPhysicalTransform. Explicit removals can
/// exclude opaque ordinals after complete framing. One selected tag is owned at a time, not a document-wide
/// DIB/tag cache. Source codepage and first-save time are captured by the provider, never inferred here.</remarks>
internal static class WangNativeOutput
{
    internal static bool HasChanges(NativeOutputPage page) => page.HasModifiedLayers || !page.Edits.IsDefaultOrEmpty || !page.RemovedOrdinals.IsDefaultOrEmpty;

    /// <summary>Физическая геометрия также требует проверенной перезаписи тега, даже без явной правки отметок.</summary>
    internal static bool NeedsRewrite(NativeOutputPage page, ClassicTiffOutputSource.Directory directory) => HasChanges(page) ||
        TiffPhysicalPageEncoder.GeometryChanged(page) && directory.Tags.Any(tag => tag.Number == 32932);

    /// <summary>Проверяет и преобразует каждый целевой оригинал до сборки ограниченного результата; возвращённый тег принадлежит вызывающей стороне.</summary>
    internal static byte[] Prepare(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory,
        NativeOutputPage page, NativeOutputPlan plan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (page.Annotations != NativeAnnotationOutput.Keep ||
            page.Edits.IsDefaultOrEmpty && page.HasModifiedLayers ||
            !page.Edits.IsDefaultOrEmpty && page.Page.Tiff!.Orientation != 1)
            throw new UnsupportedDocumentFeaturesException();
        var originalTag = directory.Tags.SingleOrDefault(tag => tag.Number == 32932);
        var original = originalTag is null ? [] : new byte[checked((int)originalTag.Bytes)];
        if (originalTag is not null) ClassicTiffOutputSource.ReadAt(source.Guard, originalTag.Position, original);
        return Prepare(original, page, plan, token);
    }

    /// <summary>Создаёт тег Wang локальных растровых заметок без исходных номеров по тем же контрактам создания и физического преобразования, что TIFF.</summary>
    /// <remarks>The raster writer supplies verified orientation-one pixels. Captured encoding/time remain required;
    /// no source annotation is invented and the caller owns the returned bounded tag until writing/hash capture.</remarks>
    internal static byte[] PrepareNewRaster(NativeOutputPage page, NativeOutputPlan plan, CancellationToken token)
    {
        if (page.Page.Raster?.Orientation != 1 || page.Annotations != NativeAnnotationOutput.Keep ||
            !page.RemovedOrdinals.IsDefaultOrEmpty || page.Edits.IsDefaultOrEmpty || !page.HasModifiedLayers ||
            page.Edits.Any(edit => edit.SourceOrdinal is not null)) throw new UnsupportedDocumentFeaturesException();
        return Prepare([], page, plan, token);
    }

    /// <summary>Один ограниченный путь сборки существующих записей TIFF и новых растровых заметок с сохранением физической геометрии источника вызывающей стороны.</summary>
    private static byte[] Prepare(byte[] original, NativeOutputPage page, NativeOutputPlan plan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var values = WangAnnotationValueReader.Read(WangAnnotationEnvelope.TakeOwnership(original), plan.SourceCodePage ?? 0, token);
        if (values.Original.Issue != WangAnnotationEnvelopeIssue.None) throw new UnsupportedDocumentFeaturesException();
        var patches = new Dictionary<int, WangAnnotationPatch>(); var added = new List<WangNewAnnotationMark>();
        var targeted = new HashSet<int>(); var byOrdinal = values.Marks.ToDictionary(mark => mark.Ordinal);
        if (!page.Edits.IsDefaultOrEmpty)
            foreach (var edit in page.Edits)
            {
                token.ThrowIfCancellationRequested(); edit.Validate();
                if (edit.SourceOrdinal is { } ordinal)
                {
                    if (!targeted.Add(ordinal) || !byOrdinal.TryGetValue(ordinal, out var mark) ||
                        !page.RemovedOrdinals.IsDefaultOrEmpty && page.RemovedOrdinals.Contains(ordinal))
                        throw new UnsupportedDocumentFeaturesException();
                    var projected = AnnotationInspectionDecoder.Project(mark, page.Page.Tiff!.Orientation);
                    if (!projected.CanEdit || edit.Kind != projected.Kind || edit.IndexLabel != projected.IndexLabel)
                        throw new UnsupportedDocumentFeaturesException();
                    var attributes = mark.Attributes!;
                    if (edit.CreationUnixSeconds is { } created && created != attributes.UnixSeconds)
                        throw new UnsupportedDocumentFeaturesException();
                    var bounds = Bounds(edit.Bounds);
                    if (bounds != attributes.Bounds) Inside(bounds, page.Page);
                    uint width = Unsigned(edit.Style.LineWidth);
                    var font = Font(edit.Style.Font, attributes.Font);
                    var replacement = attributes with
                    { Bounds = bounds, PrimaryColor = edit.Style.PrimaryColor, SecondaryColor = edit.Style.SecondaryColor, LineWidth = width, Font = font };
                    WangMarkText? text = edit.Text != projected.Text ?
                        mark.Text is { } previous ? previous with { Value = edit.Text } : throw new UnsupportedDocumentFeaturesException() : null;
                    if (edit.Text is null && mark.Text?.Value is not null || edit.Group is null && projected.Group is not null)
                        throw new UnsupportedDocumentFeaturesException();
                    patches.Add(ordinal, new(replacement == attributes ? null : replacement, text,
                        Group: edit.Group != projected.Group ? edit.Group : null));
                }
                else
                {
                    if ((edit.CreationUnixSeconds ?? plan.FirstSaveUnixSeconds) is not { } time) throw new UnsupportedDocumentFeaturesException();
                    uint kind = edit.Kind switch { "Frame" => 5, "Marker" => 6, "Text" => 7, "Note" => 10, _ => throw new UnsupportedDocumentFeaturesException() };
                    var emptyFont = new WangMarkFont(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, "");
                    var attributes = new WangMarkAttributes(kind, Bounds(edit.Bounds), edit.Style.PrimaryColor, edit.Style.SecondaryColor,
                        0, 0, Unsigned(edit.Style.LineWidth), 0, 0, Font(edit.Style.Font, emptyFont), 0, time, 1, 1046591, ImmutableArray.CreateRange(new int[10]));
                    bool textKind = kind is 7 or 10;
                    Inside(attributes.Bounds, page.Page);
                    if (!textKind && edit.Text is not null) throw new UnsupportedDocumentFeaturesException();
                    // Сохраняем проверенные значения конструктора создания прежней системы. Отсутствующее DPI страницы не выводится из локальных исходных настроек отметки.
                    added.Add(new(attributes, edit.Group ?? "[Без имени]", edit.IndexLabel ?? "1",
                        textKind ? new(0, 0, 0, edit.Text, ReadOnlyMemory<byte>.Empty) : null,
                        textKind ? new(1, 1000, 96, 96, 96, 96, 0, 0, []) : null));
                }
            }
        WangPhysicalTransform.Apply(values, patches, added, page, token);
        return WangAnnotationValueWriter.Rewrite(values, patches,
            page.RemovedOrdinals.IsDefault ? [] : page.RemovedOrdinals, added, token);
    }

    /// <summary>RECT Wang и поля линий и шрифтов не представляют дробные и переполненные переносимые значения; отказ предшествует выводу вместо усечения.</summary>
    private static WangMarkBounds Bounds(NativeAnnotationBounds bounds) =>
        new(Integer(bounds.X), Integer(bounds.Y), Integer(bounds.X + bounds.Width), Integer(bounds.Y + bounds.Height));
    private static int Integer(double value) => double.IsFinite(value) && value >= int.MinValue && value <= int.MaxValue && value == Math.Truncate(value)
        ? (int)value : throw new UnsupportedDocumentFeaturesException();
    private static uint Unsigned(double value) => double.IsFinite(value) && value >= 0 && value <= uint.MaxValue && value == Math.Truncate(value)
        ? (uint)value : throw new UnsupportedDocumentFeaturesException();

    private static void Inside(WangMarkBounds bounds, NativeEditingPage page)
    {
        if (bounds.Left < 0 || bounds.Top < 0 || bounds.Right > page.Width || bounds.Bottom > page.Height ||
            bounds.Right <= bounds.Left || bounds.Bottom <= bounds.Top) throw new UnsupportedDocumentFeaturesException();
    }

    /// <summary>Сохраняет все исходные непредставленные признаки и неизменные скалярные значения; явные правки стиля заменяют только поддерживаемые поля.</summary>
    private static WangMarkFont Font(NativeAnnotationFont? value, WangMarkFont previous)
    {
        if (value is null) return previous;
        byte Flag(bool changed, byte original) => (original == 1) == changed ? original : changed ? (byte)1 : (byte)0;
        return previous with
        {
            Height = Integer(value.PointSize),
            Weight = value.Weight,
            Face = value.Family,
            Italic = Flag(value.Italic, previous.Italic),
            Underline = Flag(value.Underline, previous.Underline),
            Strikeout = Flag(value.Strikeout, previous.Strikeout)
        };
    }
}
