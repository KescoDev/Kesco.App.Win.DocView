using System.Globalization;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Отложенная проверка исходных слоёв только рабочего процесса; ресурсы источника неизменны и не входят в историю метаданных.</summary>
/// <remarks>One synchronous request in its deadline/job-isolated process; parent cancellation terminates it.
/// Owns all read/PDF handles and closes them before Ready. It does not draw, write output, follow links or infer
/// unknown encodings. Complete bounded projection precedes publication; a parsed prefix is never complete.
/// TIFF orientation normalization/PDF AP editing remain explicit pending capabilities, not invented metadata.</remarks>
public static class AnnotationInspectionDecoder
{
    /// <summary>Выдаёт ограниченные сообщения Start/Mark/Ready после полной проверки и преобразования источника.</summary>
    public static void Inspect(AnnotationInspectionRequest request, Action<AnnotationInspectionReply> publish, IRasterPageDecoder? rasterDecoder = null)
    {
        AnnotationInspectionProtocol.Validate(request); ArgumentNullException.ThrowIfNull(publish);
        using var source = File.Open(request.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (source.Length != request.ExpectedBytes) throw new FileMetadataMismatchException();
        NativeAnnotationMark[] marks; bool opaque;
        if (request.Format == "TIF") (marks, opaque) = Tiff(source, request);
        else if (request.Format == "PDF") (marks, opaque) = Pdf(source, request);
        else (marks, opaque) = Raster(source, request, rasterDecoder);
        long characters = 0; var ordinals = new HashSet<int>();
        foreach (var mark in marks)
        {
            AnnotationInspectionProtocol.Validate(mark);
            if (!ordinals.Add(mark.Ordinal)) throw new InvalidDataException("Duplicate native layer identity.");
            characters += AnnotationInspectionProtocol.Characters(mark);
            if (characters > AnnotationInspectionProtocol.MaximumCharacters) throw new UnsupportedDocumentFeaturesException();
        }
        publish(new("Start", marks.Length, 0, HasOpaqueContent: opaque));
        for (int index = 0; index < marks.Length; index++) publish(new("Mark", marks.Length, index, marks[index]));
        publish(new("Ready", marks.Length, marks.Length));
    }

    /// <summary>Локальные JPEG/PNG/BMP не имеют собственных слоёв Wang/PDF; проверяет защищённую страницу до сообщения об этом конкретном пустом наборе.</summary>
    /// <remarks>This is not an assertion that EXIF/XMP/ICC are disposable. Original metadata stays in the artifact;
    /// conversion must independently prove preservation or obtain an explicit policy before writing a new format.</remarks>
    private static (NativeAnnotationMark[] Marks, bool Opaque) Raster(FileStream source, AnnotationInspectionRequest request, IRasterPageDecoder? decoder)
    {
        Span<byte> header = stackalloc byte[16]; int count = source.Read(header);
        if (!NativeSourceFormat.Matches(request.Format, header[..count]) || NativeSourceFormat.FromPath(request.FilePath) != request.Format)
            throw new FileMetadataMismatchException();
        var raw = decoder?.Inspect(request.FilePath, request.Format) ?? throw new NotSupportedException("Raster backend unavailable.");
        var density = RasterDensityReader.Read(source, request.Format);
        if (request.Page.Raster != new NativeRasterPage(raw.Width, raw.Height, raw.Orientation, density.X, density.Y))
            throw new FileMetadataMismatchException();
        return ([], false);
    }
    /// <summary>Читает проверенный выбранный тег; неподдерживаемый формат пакетов явно остаётся непрозрачным, а не считается успешной пустой страницей.</summary>
    private static (NativeAnnotationMark[] Marks, bool Opaque) Tiff(FileStream source, AnnotationInspectionRequest request)
    {
        byte[]? tag = WangTiffTagReader.Read(source, request.Page.SourcePageIndex);
        if (tag is null) return ([], false);
        var envelope = WangAnnotationEnvelope.TakeOwnership(tag);
        if (envelope.Issue != WangAnnotationEnvelopeIssue.None) return ([], true);
        var values = WangAnnotationValueReader.Read(envelope, request.SourceCodePage ?? 0);
        var projected = values.Marks.Select(mark => Project(mark, request.Page.Tiff!.Orientation)).ToArray();
        bool opaque = values.Issues.Length != 0 || values.Marks.Any(mark => mark.Issues.Length != 0) || request.Page.Tiff!.Orientation != 1 ||
            projected.Any(mark => !mark.CanEdit);
        return (projected.OrderBy(mark => int.TryParse(mark.IndexLabel, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) ? index : int.MaxValue).ToArray(), opaque);
    }
    /// <summary>Преобразует только проверенные метаданные; встроенные и неизвестные байты не заменяются выдуманной редактируемой фигурой.</summary>
    internal static NativeAnnotationMark Project(WangAnnotationMark mark, int orientation)
    {
        if (mark.Attributes is not { } attributes) return new(mark.Ordinal, "Opaque", Group: mark.Group, IndexLabel: mark.Index);
        string kind = attributes.Kind switch { 1 or 2 => "Image", 3 or 4 => "Line", 5 => "Frame", 6 => "Marker", 7 => "Text", 10 => "Note", _ => "Other" };
        NativeAnnotationBounds? bounds = null;
        var raw = attributes.Bounds;
        if (orientation == 1 && raw.Right >= raw.Left && raw.Bottom >= raw.Top)
            bounds = new(raw.Left, raw.Top, (double)raw.Right - raw.Left, (double)raw.Bottom - raw.Top);
        NativeAnnotationFont? font = null;
        var originalFont = attributes.Font;
        if (!string.IsNullOrEmpty(originalFont.Face) && originalFont.Height is > 0 and <= 4096 && originalFont.Weight is >= 0 and <= 1000)
            font = new(originalFont.Face, originalFont.Height, originalFont.Weight, originalFont.Italic == 1, originalFont.Underline == 1, originalFont.Strikeout == 1);
        var style = new NativeAnnotationStyle(attributes.PrimaryColor, attributes.SecondaryColor, attributes.LineWidth, font);
        bool editable = orientation == 1 && mark.Issues.Length == 0 && bounds is { Width: > 0, Height: > 0 } &&
            kind is "Frame" or "Marker" or "Text" or "Note" && (kind is "Frame" or "Marker" || font is not null && mark.Text?.Value is not null);
        return new(mark.Ordinal, kind, bounds, mark.Group, mark.Index, style, mark.Text?.Value, editable);
    }
    /// <summary>Читает идентификаторы PDF, Unicode и прямоугольники, сохраняя ресурсы оформления в защищённом источнике.</summary>
    /// <remarks>Inspection executes no JavaScript/form actions and never draws a GDI imitation. Handles and library
    /// belong to this one-shot process. Detached metadata does not grant appearance-editing capability.</remarks>
    private static (NativeAnnotationMark[] Marks, bool Opaque) Pdf(FileStream source, AnnotationInspectionRequest request)
    {
        Span<byte> header = stackalloc byte[1024]; int bytes = source.Read(header);
        if (header[..bytes].IndexOf("%PDF-"u8) < 0) throw new FileMetadataMismatchException();
        fpdfview.FPDF_InitLibrary();
        try
        {
            var document = fpdfview.FPDF_LoadDocument(request.FilePath, null) ?? throw new InvalidDataException("PDF inspection failed.");
            try
            {
                if (fpdfview.FPDF_GetPageCount(document) != request.ExpectedPages) throw new FileMetadataMismatchException();
                var page = fpdfview.FPDF_LoadPage(document, request.Page.SourcePageIndex) ?? throw new InvalidDataException("PDF page missing.");
                try
                {
                    var marks = PdfAnnotationMetadataReader.Read(page, request.Page);
                    return (marks, marks.Length != 0 || fpdf_formfill.FPDF_GetFormType(document) != 0);
                }
                finally { fpdfview.FPDF_ClosePage(page); }
            }
            finally { fpdfview.FPDF_CloseDocument(document); }
        }
        finally { fpdfview.FPDF_DestroyLibrary(); }
    }
}
