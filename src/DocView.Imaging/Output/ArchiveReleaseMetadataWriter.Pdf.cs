using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

public static partial class ArchiveReleaseMetadataWriter
{
    /// <summary>Ограниченное последовательное добавление метаданных в исключительный подготовленный поток с последующим чтением обратно через PDFium.</summary>
    /// <remarks>Only cross-reference records and the information dictionary are inspected; page/content streams remain untouched.
    /// Refuses encryption/signatures/interactive forms before modification; worker job also bounds malicious expansion.
    /// Existing Keywords survive as a prefix. Original page boxes/rotation and layer count must survive independent reopen.</remarks>
    private static void WritePdf(NativeOutputPlan plan, PreparedNativeOutput prepared, string mark, CancellationToken token)
    {
        var before = ReadPdf(plan, prepared, token);
        string expected = before.Keywords.Length == 0 ? mark : before.Keywords + " " + mark;
        if ((long)expected.Length * 2 + 2 > 128 * 1024) throw new UnsupportedDocumentFeaturesException();
        using (var stream = File.Open(plan.OutputPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            token.ThrowIfCancellationRequested();
            PdfIncrementalMetadataAppender.Append(stream, expected, plan.MaximumBytes, token);
        }
        var after = ReadPdf(plan, prepared, token);
        if (after.Keywords != expected || !after.Layers.SequenceEqual(before.Layers)) throw new FileMetadataMismatchException();
    }

    /// <summary>Владеет одним изолированным сроком жизни PDFium, не пересекающимся с использованием библиотеки средством записи.</summary>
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
