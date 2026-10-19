using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Обрезка, поворот средствами формата и отражение без аннотаций только рабочего процесса на изолированной одностраничной выходной копии.</summary>
/// <remarks>The enclosing writer must import into a private single-page document before calling, keeping
/// shared source/resources untouched. Owns its loaded page/matrix/rectangle; caller owns the document and
/// serialization/reopen. No rasterization, DB access, permission grant or save receipt. Errors may leave
/// this disposable private copy partially changed; discard it, never retry on the same mutated document.
/// Pure crop/rotation preserve native annotation AP. Mirror with retained layers remains unsupported
/// because PDFium's annotation transform changes Rect without a complete appearance transformation.</remarks>
public static class PdfNativePageEditing
{
    /// <summary>Применяет зафиксированные исходные обрезку и отражения, затем четверти оборота по часовой стрелке ровно один раз.</summary>
    /// <remarks>Single-page isolation is mandatory: the native content transform also updates pattern
    /// resource matrices, which must not alter other pages in a shared output/source document. CPU/native
    /// work is synchronous only inside the separately supervised worker; its caller owns cancellation.</remarks>
    public static void Apply(FpdfDocumentT singlePageCopy, NativeEditingPage prepared, PageRenderRegion crop,
        int quarterTurns, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(singlePageCopy); ArgumentNullException.ThrowIfNull(prepared); ArgumentNullException.ThrowIfNull(crop);
        if (quarterTurns is < 0 or > 3 || prepared.Pdf is null || prepared.Tiff is not null || fpdfview.FPDF_GetPageCount(singlePageCopy) != 1)
            throw new ArgumentException("Invalid isolated PDF page edit.");
        crop.ValidateWithin(prepared.Width, prepared.Height, integralPixels: false); token.ThrowIfCancellationRequested();
        var geometry = PdfSourceGeometry.TryCreate(prepared) ?? throw new UnsupportedDocumentFeaturesException();
        var page = fpdfview.FPDF_LoadPage(singlePageCopy, 0) ?? throw new InvalidDataException("Missing isolated PDF page.");
        try
        {
            var actual = PdfNativeGeometry.Read(page);
            // Импорт может материализовать унаследованные непосредственные рамки; сравниваем действующий смысл с исследованным источником.
            if (actual.QuarterTurns != prepared.Pdf.QuarterTurns || actual.EffectiveBox != prepared.Pdf.EffectiveBox ||
                fpdfview.FPDF_GetPageWidthF(page) != prepared.Width || fpdfview.FPDF_GetPageHeightF(page) != prepared.Height)
                throw new FileMetadataMismatchException();
            if (crop.FlipX || crop.FlipY) Mirror(page, geometry, crop, quarterTurns, token);
            else
            {
                bool cropped = crop.X != 0 || crop.Y != 0 || crop.Width != prepared.Width || crop.Height != prepared.Height;
                if (cropped)
                {
                    var box = geometry.Denormalize(new(crop.X, crop.Y, crop.Width, crop.Height));
                    fpdf_transformpage.FPDFPageSetMediaBox(page, Single(box.Left), Single(box.Bottom), Single(box.Right), Single(box.Top));
                    fpdf_transformpage.FPDFPageSetCropBox(page, Single(box.Left), Single(box.Bottom), Single(box.Right), Single(box.Top));
                }
                if (quarterTurns != 0) fpdf_edit.FPDFPageSetRotation(page, (actual.QuarterTurns + quarterTurns) % 4);
            }
            token.ThrowIfCancellationRequested();
            double expectedWidth = crop.Width, expectedHeight = crop.Height;
            if (quarterTurns % 2 != 0) (expectedWidth, expectedHeight) = (expectedHeight, expectedWidth);
            if (!PdfSourceGeometry.NearlyEqual(expectedWidth, fpdfview.FPDF_GetPageWidthF(page)) ||
                !PdfSourceGeometry.NearlyEqual(expectedHeight, fpdfview.FPDF_GetPageHeightF(page)))
                throw new InvalidDataException("Edited native PDF dimensions disagree.");
        }
        finally { fpdfview.FPDF_ClosePage(page); }
    }

    /// <summary>Однократно оборачивает исходное содержимое обрезкой и аффинной матрицей выходных координат, сохраняя текст и ресурсы.</summary>
    private static void Mirror(FpdfPageT page, PdfSourceGeometry geometry, PageRenderRegion crop, int turns, CancellationToken token)
    {
        int annotations = fpdf_annot.FPDFPageGetAnnotCount(page);
        if (annotations != 0) throw new UnsupportedDocumentFeaturesException();
        var transform = geometry.CanonicalCrop(crop);
        using var matrix = new FS_MATRIX_
        {
            A = Single(transform.A),
            B = Single(transform.B),
            C = Single(transform.C),
            D = Single(transform.D),
            E = Single(transform.E),
            F = Single(transform.F)
        };
        using var clip = new FS_RECTF_ { Left = 0, Bottom = 0, Right = Single(crop.Width), Top = Single(crop.Height) };
        token.ThrowIfCancellationRequested();
        int objects = fpdf_edit.FPDFPageCountObjects(page);
        if (objects < 0) throw new InvalidDataException("Invalid native PDF content count.");
        if (objects != 0 && fpdf_transformpage.FPDFPageTransFormWithClip(page, matrix, clip) == 0)
            throw new UnsupportedDocumentFeaturesException();
        // Страницы без содержимого и слоёв пусты; их геометрию можно менять без создания вымышленного потока содержимого.
        fpdf_edit.FPDFPageSetRotation(page, 0);
        fpdf_transformpage.FPDFPageSetMediaBox(page, 0, 0, clip.Right, clip.Top);
        fpdf_transformpage.FPDFPageSetCropBox(page, 0, 0, clip.Right, clip.Top);
        if (turns != 0) fpdf_edit.FPDFPageSetRotation(page, turns);
    }

    /// <summary>Отклоняет неконечные и непредставимые исходные координаты до передачи через ABI float PDFium.</summary>
    private static float Single(double value)
    {
        float result = (float)value;
        if (!double.IsFinite(value) || !float.IsFinite(result)) throw new UnsupportedDocumentFeaturesException();
        return result;
    }
}
