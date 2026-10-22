using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Appends one transparent appearance Form to a private native page before normal crop/rotation.</summary>
internal static class PdfExternalOverlays
{
    internal static void Apply(FpdfDocumentT document, NativeOutputPage intent, INativeOutputOverlayRenderer? renderer,
        PdfAnnotationAuthoring.Budget budget, CancellationToken token)
    {
        if (intent.ExternalOverlays is not { HasContent: true } overlays) return;
        var geometry = PdfSourceGeometry.TryCreate(intent.Page) ?? throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.PhysicalGeometry);
        byte[] bytes = (renderer ?? throw new UnsupportedDocumentFeaturesException()).CreatePdf(overlays, intent.Page.Width, intent.Page.Height, token);
        if (bytes.Length is < 1 or > IPdfAnnotationAppearance.MaximumBytes) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.OutputCapacity);
        budget.Charge(bytes.Length);
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            var source = fpdfview.FPDF_LoadMemDocument(pin.AddrOfPinnedObject(), bytes.Length, null) ?? throw new InvalidDataException("External PDF overlay unavailable.");
            try
            {
                if (fpdfview.FPDF_GetPageCount(source) != 1) throw new InvalidDataException("Invalid external PDF overlay page count.");
                var page = fpdfview.FPDF_LoadPage(document, 0) ?? throw new InvalidDataException("External overlay destination unavailable.");
                try
                {
                    var template = fpdf_ppo.FPDF_NewXObjectFromPage(document, source, 0) ?? throw new IOException("External overlay import failed.");
                    try
                    {
                        var form = fpdf_ppo.FPDF_NewFormObjectFromXObject(template) ?? throw new IOException("External overlay Form unavailable."); bool transferred = false;
                        try
                        {
                            var m = geometry.PlaceAppearance(new(0, 0, intent.Page.Width, intent.Page.Height), 0);
                            fpdf_edit.FPDFPageObjTransform(form, m.A, m.B, m.C, m.D, m.E, m.F);
                            fpdf_edit.FPDFPageInsertObject(page, form); transferred = true;
                            if (fpdf_edit.FPDFPageGenerateContent(page) == 0) throw new IOException("External overlay content generation failed.");
                        }
                        finally { if (!transferred) fpdf_edit.FPDFPageObjDestroy(form); }
                    }
                    finally { fpdf_ppo.FPDF_CloseXObject(template); }
                }
                finally { fpdfview.FPDF_ClosePage(page); }
            }
            finally { fpdfview.FPDF_CloseDocument(source); }
        }
        finally { pin.Free(); Array.Clear(bytes); }
        token.ThrowIfCancellationRequested();
    }
}
