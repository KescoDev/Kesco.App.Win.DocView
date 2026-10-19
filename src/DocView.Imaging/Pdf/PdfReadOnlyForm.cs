using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Статическое оформление AcroForm во владении запроса; без платформы JavaScript, ввода, действий и сохранения.</summary>
/// <remarks>PDFium renders widget appearances through FFLDraw rather than the ordinary annotation flag.
/// The borrowed page/document outlive this owner. Callbacks and form-info allocation remain rooted until
/// the form environment closes. Only the already-loaded page may be returned to the native engine.</remarks>
internal sealed class PdfReadOnlyForm : IDisposable
{
    private readonly FPDF_FORMFILLINFO info;
    private readonly FpdfFormHandleT handle;
    private readonly FpdfPageT page;

    internal PdfReadOnlyForm(FpdfDocumentT document, FpdfPageT page, int index)
    {
        this.page = page;
        info = new FPDF_FORMFILLINFO
        {
            Version = 1,
            FFI_GetPage = (_, _, requested) => requested == index ? page.__Instance : IntPtr.Zero,
            FFI_GetCurrentPage = (_, _) => page.__Instance,
            FFI_GetRotation = (_, _) => fpdf_edit.FPDFPageGetRotation(page)
        };
        FpdfFormHandleT? opened = null;
        try
        {
            handle = opened = fpdf_formfill.FPDFDOC_InitFormFillEnvironment(document, info)
                ?? throw new InvalidDataException("PDF form appearance environment unavailable.");
            fpdf_formfill.FORM_OnAfterLoadPage(page, handle);
        }
        catch
        {
            try { if (opened is not null) fpdf_formfill.FPDFDOC_ExitFormFillEnvironment(opened); }
            finally { info.Dispose(); }
            throw;
        }
    }

    internal void Draw(FpdfBitmapT bitmap, int left, int top, int width, int height, int rotation)
        => fpdf_formfill.FPDF_FFLDraw(handle, bitmap, page, left, top, width, height, rotation, 0);

    public void Dispose()
    {
        try { fpdf_formfill.FORM_OnBeforeClosePage(page, handle); }
        finally { try { fpdf_formfill.FPDFDOC_ExitFormFillEnvironment(handle); } finally { info.Dispose(); } }
    }
}
