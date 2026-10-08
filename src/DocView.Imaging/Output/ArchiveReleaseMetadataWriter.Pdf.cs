using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;
using PdfSharp.Pdf.IO;

namespace DocView.Imaging;

public static partial class ArchiveReleaseMetadataWriter
{
    /// <summary>Bounded PDFsharp metadata rewrite of one exclusively owned prepared stream, followed by PDFium read-back.</summary>
    /// <remarks>PDFsharp eagerly reads indirect objects before returning. No extra file/store or raster buffer.
    /// Refuses encryption/signatures/interactive forms before modification; worker job also bounds malicious expansion.
    /// Existing Keywords survive as a prefix. Original page boxes/rotation and layer count must survive independent reopen.</remarks>
    private static void WritePdf(NativeOutputPlan plan, PreparedNativeOutput prepared, string mark, CancellationToken token)
    {
        if (prepared.Bytes > 64L * 1024 * 1024 || prepared.PageCount > 1024) throw new UnsupportedDocumentFeaturesException();
        var before = ReadPdf(plan, prepared, token);
        string expected = before.Keywords.Length == 0 ? mark : before.Keywords + " " + mark;
        using (var stream = File.Open(plan.OutputPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        using (var document = PdfReader.Open(stream, PdfDocumentOpenMode.Modify))
        {
            token.ThrowIfCancellationRequested();
            if (document.PageCount != prepared.PageCount || document.Info.Keywords != before.Keywords) throw new FileMetadataMismatchException();
            document.Info.Keywords = expected;
            stream.Position = 0; stream.SetLength(0); document.Save(stream, closeStream: false);
            if (stream.Length > plan.MaximumBytes) throw new UnsupportedDocumentFeaturesException();
            stream.Flush(flushToDisk: true);
        }
        var after = ReadPdf(plan, prepared, token);
        if (after.Keywords != expected || !after.Layers.SequenceEqual(before.Layers)) throw new FileMetadataMismatchException();
    }

    /// <summary>Owns one isolated PDFium lifetime; never overlaps the output writer's native lifetime.</summary>
    private static (string Keywords, int[] Layers) ReadPdf(NativeOutputPlan plan, PreparedNativeOutput prepared, CancellationToken token)
    {
        fpdfview.FPDF_InitLibrary();
        try
        {
            var document = fpdfview.FPDF_LoadDocument(plan.OutputPath, null) ?? throw new FileMetadataMismatchException();
            try
            {
                if (fpdfview.FPDF_GetPageCount(document) != prepared.PageCount || fpdfview.FPDF_GetSecurityHandlerRevision(document) >= 0 ||
                    fpdf_signature.FPDF_GetSignatureCount(document) != 0 || fpdf_formfill.FPDF_GetFormType(document) != 0)
                    throw new UnsupportedDocumentFeaturesException();
                ulong length = fpdf_doc.FPDF_GetMetaText(document, "Keywords", IntPtr.Zero, 0);
                if (length > 128 * 1024 || (length & 1) != 0) throw new UnsupportedDocumentFeaturesException();
                string keywords = string.Empty;
                if (length > 2)
                {
                    IntPtr buffer = Marshal.AllocHGlobal(checked((int)length));
                    try
                    {
                        if (fpdf_doc.FPDF_GetMetaText(document, "Keywords", buffer, length) != length) throw new FileMetadataMismatchException();
                        keywords = Marshal.PtrToStringUni(buffer, checked((int)length / 2 - 1)) ?? throw new FileMetadataMismatchException();
                    }
                    finally { Marshal.FreeHGlobal(buffer); }
                }
                int[] layers = new int[prepared.PageCount];
                for (int index = 0; index < prepared.PageCount; index++)
                {
                    token.ThrowIfCancellationRequested(); var page = fpdfview.FPDF_LoadPage(document, index) ?? throw new FileMetadataMismatchException();
                    try
                    {
                        var facts = prepared.Pages[index];
                        if (fpdfview.FPDF_GetPageWidthF(page) != facts.Width || fpdfview.FPDF_GetPageHeightF(page) != facts.Height ||
                            PdfNativeGeometry.Read(page) != facts.Pdf) throw new FileMetadataMismatchException();
                        layers[index] = fpdf_annot.FPDFPageGetAnnotCount(page);
                    }
                    finally { fpdfview.FPDF_ClosePage(page); }
                }
                return (keywords, layers);
            }
            finally { fpdfview.FPDF_CloseDocument(document); }
        }
        finally { fpdfview.FPDF_DestroyLibrary(); }
    }
}
