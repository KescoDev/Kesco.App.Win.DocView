using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Читает группы документа только в рабочем процессе; получает подписи авторов без отрисовки страниц, текста и DIB.</summary>
/// <remarks>One synchronous isolated request owns its source/PDF handles. The parent owns cancellation via
/// process termination. TIFF traverses its chain once, PDF opens one document and one page at a time. Only a
/// complete bounded distinct catalog is published. Malformed/unknown author fields cannot become empty success.</remarks>
public static class AnnotationGroupDecoder
{
    /// <summary>Выдаёт однозначную последовательность групп с порядковым сравнением только после полной проверки метаданных.</summary>
    public static void Inspect(AnnotationGroupRequest request, Action<AnnotationGroupReply> publish)
    {
        AnnotationGroupProtocol.Validate(request); ArgumentNullException.ThrowIfNull(publish);
        using var source = File.Open(request.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (source.Length != request.ExpectedBytes) throw new FileMetadataMismatchException();
        var groups = new HashSet<string>(StringComparer.Ordinal); long characters = 0;
        void Add(int page, string? group)
        {
            if (string.IsNullOrEmpty(group)) return;
            AnnotationGroupProtocol.ValidateGroup(group);
            if (request.ValidationOnlyPages is { } validation && Array.BinarySearch(validation, page) >= 0) return;
            if (!groups.Add(group)) return;
            characters += group.Length;
            if (groups.Count > AnnotationGroupProtocol.MaximumGroups || characters > AnnotationGroupProtocol.MaximumCharacters)
                throw new UnsupportedDocumentFeaturesException();
        }
        if (request.Format == "TIF")
            WangTiffTagReader.VisitPages(source, request.ExpectedPages, request.Pages, (page, tag) => Tiff(tag, request.SourceCodePage, group => Add(page, group)));
        else if (request.Format == "PDF") Pdf(source, request, Add);
        else
        {
            Span<byte> header = stackalloc byte[16]; int count = source.Read(header);
            if (!NativeSourceFormat.Matches(request.Format, header[..count])) throw new FileMetadataMismatchException();
            // Локальные растровые артефакты не имеют слоя автора Wang/PDF; исходные EXIF/XMP остаются нетронутыми.
        }
        var ordered = groups.Order(StringComparer.Ordinal).ToArray(); publish(new("Start", ordered.Length, 0));
        for (int index = 0; index < ordered.Length; index++) publish(new("Group", ordered.Length, index, ordered[index]));
        publish(new("Ready", ordered.Length, ordered.Length));
    }
    /// <summary>Декодирует только блоки OiGroup уровня отметки; прочие исходные данные остаются неисполняемыми в ограниченной оболочке.</summary>
    private static void Tiff(byte[]? tag, int? codePage, Action<string?> add)
    {
        if (tag is null) return;
        var envelope = WangAnnotationEnvelope.TakeOwnership(tag);
        if (envelope.Issue != WangAnnotationEnvelopeIssue.None) throw new UnsupportedDocumentFeaturesException();
        // Используем то же решение о кодировке каждого тега, что и предпросмотр, анализ и вывод Keep, включая подписи,
        // байты которых сами по себе допустимы в UTF-8, хотя другое поле определяет запасную Windows-1251.
        int effectiveCodePage = WangAnnotationValueReader.Read(envelope, codePage ?? 0).SourceCodePage;
        var encoding = WangAnnotationValueReader.EncodingFor(effectiveCodePage); bool mark = false, hasGroup = false;
        foreach (var block in envelope.Blocks)
        {
            if (block.Kind == 5) { mark = true; hasGroup = false; continue; }
            if (!mark || block.Kind == 2 || block.Name != "OiGroup") continue;
            if (hasGroup) throw new UnsupportedDocumentFeaturesException(); hasGroup = true;
            var bytes = envelope.BorrowPayload(block).Span;
            if (bytes.Length > WangAnnotationValueReader.MaximumLabelBytes) throw new UnsupportedDocumentFeaturesException();
            if (bytes.IsEmpty) continue;
            if (encoding is null) throw new UnsupportedDocumentFeaturesException();
            add(encoding.GetString(bytes).TrimEnd('\0'));
        }
    }
    /// <summary>Заимствует каждую аннотацию PDF только на время строгого чтения подписи автора /T; без отрисовки AP и содержимого.</summary>
    private static void Pdf(FileStream source, AnnotationGroupRequest request, Action<int, string?> add)
    {
        Span<byte> header = stackalloc byte[1024]; int count = source.Read(header);
        if (header[..count].IndexOf("%PDF-"u8) < 0) throw new FileMetadataMismatchException();
        fpdfview.FPDF_InitLibrary();
        try
        {
            var document = fpdfview.FPDF_LoadDocument(request.FilePath, null) ?? throw new InvalidDataException("PDF groups unavailable.");
            try
            {
                if (fpdfview.FPDF_GetPageCount(document) != request.ExpectedPages) throw new FileMetadataMismatchException();
                foreach (int index in request.Pages)
                {
                    var page = fpdfview.FPDF_LoadPage(document, index) ?? throw new InvalidDataException("PDF group page unavailable.");
                    try
                    {
                        int marks = fpdf_annot.FPDFPageGetAnnotCount(page);
                        if (marks is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
                        for (int ordinal = 0; ordinal < marks; ordinal++)
                        {
                            var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new UnsupportedDocumentFeaturesException();
                            try { add(index, PdfAnnotationMetadataReader.ReadGroupForFiltering(annotation, AnnotationInspectionProtocol.MaximumLabelCharacters)); }
                            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
                        }
                    }
                    finally { fpdfview.FPDF_ClosePage(page); }
                }
            }
            finally { fpdfview.FPDF_CloseDocument(document); }
        }
        finally { fpdfview.FPDF_DestroyLibrary(); }
    }
}
