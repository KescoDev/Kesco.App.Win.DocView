using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Явное включение оформлений PDF в содержимое средствами формата до передачи итоговых отсчётов исходной сетки кодированию TIFF.</summary>
internal sealed partial class PdfTiffOutputSource
{
    /// <summary>Возвращает наличие AP библиотеки; пустой допустимый Burn обходится без копии, иначе владеет одной временной страницей допуска.</summary>
    /// <remarks>Appearance generation is bounded and repeated at write, with separate cumulative budgets.
    /// This avoids retaining every page/AP between passes. Late flatten/decode failures still belong to
    /// the output owner's registered cleanup and do not alter the source or switch layer policy.</remarks>
    private bool PreflightBurn(FpdfPageT sourcePage, NativeOutputPage intent, PdfAnnotationAuthoring.Budget budget, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); int originalCount = fpdf_annot.FPDFPageGetAnnotCount(sourcePage);
        if (originalCount is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
        var removed = intent.RemovedOrdinals.IsDefaultOrEmpty ? [] : intent.RemovedOrdinals.ToHashSet();
        if (removed.Any(ordinal => ordinal < 0 || ordinal >= originalCount)) throw new FileMetadataMismatchException();
        // Ни одна правка не игнорируется: любая целевая или новая отметка должна пройти обычный путь редактирования внешним кодом.
        if (originalCount == removed.Count && intent.Edits.IsDefaultOrEmpty) return false;
        var copy = CreateBurnCopy(intent, budget, monochromeBase: false, token, out int count);
        try
        {
            var page = fpdfview.FPDF_LoadPage(copy, 0) ?? throw new FileMetadataMismatchException();
            try { PdfAnnotationBurn.Preflight(page, count, token); }
            finally { fpdfview.FPDF_ClosePage(page); }
            return count != 0;
        }
        finally { fpdfview.FPDF_CloseDocument(copy); }
    }

    /// <summary>Передаёт только окончательную непрозрачную область после общих проверок объединения и точности; закрывает временный PDF до плиток TIFF.</summary>
    private PdfBaseRaster CreateBurnRaster(NativeOutputPage intent, CancellationToken token)
    {
        var copy = CreateBurnCopy(intent, writeBudget, monochromeBase: true, token, out int count);
        try
        {
            PdfAnnotationBurn.Apply(copy, count, token);
            var page = fpdfview.FPDF_LoadPage(copy, 0) ?? throw new FileMetadataMismatchException();
            try { return PdfBaseRaster.Create(page, intent.Page, intent.Crop, token); }
            finally { fpdfview.FPDF_ClosePage(page); }
        }
        finally { fpdfview.FPDF_CloseDocument(copy); }
    }

    /// <summary>Передаёт закрытый одностраничный документ вызывающей стороне после создания и удаления исходных целей; получатель обязан закрыть его.</summary>
    /// <remarks>Monochrome rendering occurs only in the write pass and precedes coloured AP. Original
    /// source boxes/rotation remain unchanged; user crop/flips/turns are deferred to TIFF tile encoding.
    /// Failed construction destroys the copy locally; initialized library/source document are borrowed.</remarks>
    private FpdfDocumentT CreateBurnCopy(NativeOutputPage intent, PdfAnnotationAuthoring.Budget budget,
        bool monochromeBase, CancellationToken token, out int count)
    {
        token.ThrowIfCancellationRequested();
        if (!intent.Edits.IsDefaultOrEmpty && intent.Edits.Any(edit => edit.SourceOrdinal is { } ordinal &&
            !intent.RemovedOrdinals.IsDefaultOrEmpty && intent.RemovedOrdinals.Contains(ordinal)))
            throw new FileMetadataMismatchException();
        var copy = fpdf_edit.FPDF_CreateNewDocument() ?? throw new IOException("PDF TIFF Burn copy allocation failed.");
        try
        {
            int sourceIndex = intent.Page.SourcePageIndex;
            if (fpdf_ppo.FPDF_ImportPagesByIndex(copy, document, ref sourceIndex, 1, 0) == 0)
                throw new IOException("PDF TIFF Burn page import failed.");
            var page = fpdfview.FPDF_LoadPage(copy, 0) ?? throw new FileMetadataMismatchException();
            int originalCount;
            try
            {
                originalCount = fpdf_annot.FPDFPageGetAnnotCount(page);
                if (monochromeBase && NativePixelColorConversion.IsMonochrome(intent.Color))
                    _ = PdfMonochromePage.Apply(copy, page, intent.Page, intent.Crop, intent.Color, token);
            }
            finally { fpdfview.FPDF_ClosePage(page); }
            count = PdfDocumentOutputWriter.ApplyLayers(copy, intent, originalCount, appearance, budget, token, out _);
            token.ThrowIfCancellationRequested(); return copy;
        }
        catch { fpdfview.FPDF_CloseDocument(copy); throw; }
    }
}
