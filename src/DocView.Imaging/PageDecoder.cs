using System.Diagnostics;
using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Single-threaded decoder owned exclusively by the isolated worker, never loaded by the WPF process.</summary>
/// <remarks>
/// Owns PDFium initialization and every native page/document/bitmap. Calls must not overlap.
/// Files are opened read-only per request, so changes and handle ownership are explicit.
/// Cancellation/deadline is enforced by terminating the owning worker; native calls are not wrapped in Task.Run.
/// </remarks>
public sealed class PageDecoder : IDisposable
{
    private bool pdfInitialized, disposed;
    /// <summary>Creates a worker-owned decoder; PDFium is loaded only when the first PDF is requested.</summary>
    public PageDecoder() { }

    /// <summary>Renders one bounded page and transfers its BGRA buffer to the IPC writer.</summary>
    public PageFrame Render(PageRequest request)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        PageProtocol.Validate(request);
        // File access stays inside the disposable worker and reports missing/access-denied separately.
        using var sourceLease = File.Open(request.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        ValidateMetadata(sourceLease,request);
        var watch = Stopwatch.StartNew();
        var result = Path.GetExtension(request.FilePath).ToUpperInvariant() switch
        {
            ".PDF" => RenderPdf(request),
            ".TIF" or ".TIFF" => TiffPageDecoder.Render(request),
            _ => throw new NotSupportedException("Unsupported image format.")
        };
        if(request.ExpectedPages>0&&result.PageCount!=request.ExpectedPages)throw new FileMetadataMismatchException();
        return result with { DecodeMilliseconds = watch.ElapsedMilliseconds };
    }

    /// <summary>Checks bounded file identity evidence before decoding; the read lease prevents concurrent Windows writers/deleters.</summary>
    /// <remarks>Reads at most 1024 bytes. This validates declared size/format/page count, not a cryptographic content
    /// checksum. A mismatch never silently falls through to another archive copy. Native decoding remains the format parser.</remarks>
    private static void ValidateMetadata(FileStream source,PageRequest request)
    {
        if(request.ExpectedBytes is {} bytes&&source.Length!=bytes)throw new FileMetadataMismatchException();
        if(request.ExpectedFormat is null)return;
        Span<byte> header=stackalloc byte[1024];int count=source.Read(header);header=header[..count];
        bool matches=request.ExpectedFormat=="PDF"?header.IndexOf("%PDF-"u8)>=0:
            count>=4&&(header[0]==(byte)'I'&&header[1]==(byte)'I'&&(header[2] is 42 or 43)&&header[3]==0||
                header[0]==(byte)'M'&&header[1]==(byte)'M'&&header[2]==0&&(header[3] is 42 or 43));
        if(!matches)throw new FileMetadataMismatchException();
    }

    /// <summary>Releases PDFium after all per-request resources have been closed.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        if (pdfInitialized) fpdfview.FPDF_DestroyLibrary();
    }

    /// <summary>Owns nested PDF handles and pins only the bounded output frame; every exit releases resources in reverse order.</summary>
    private PageFrame RenderPdf(PageRequest request)
    {
        // TIFF-only sessions do not pay native PDF load/initialization costs or retain its working set.
        if (!pdfInitialized) { fpdfview.FPDF_InitLibrary(); pdfInitialized = true; }
        var document = fpdfview.FPDF_LoadDocument(request.FilePath, null);
        if (document is null) throw new InvalidDataException("PDF cannot be opened.");
        try
        {
            if (fpdf_formfill.FPDF_GetFormType(document) != 0) throw new UnsupportedDocumentFeaturesException();
            int count = fpdfview.FPDF_GetPageCount(document);
            if (request.PageIndex >= count) throw new ArgumentOutOfRangeException(nameof(request.PageIndex));
            var page = fpdfview.FPDF_LoadPage(document, request.PageIndex);
            if (page is null) throw new InvalidDataException("PDF page cannot be opened.");
            try
            {
                double width = fpdfview.FPDF_GetPageWidth(page), height = fpdfview.FPDF_GetPageHeight(page);
                if (request.QuarterTurns % 2 != 0) (width, height) = (height, width);
                var size = PageProtocol.Fit(width, height, request.MaxWidth, request.MaxHeight);
                byte[] pixels = new byte[checked(size.Width * size.Height * 4)];
                // PDFium borrows this pinned output buffer; no native-to-managed full-frame copy is needed.
                var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
                try
                {
                    var bitmap = fpdfview.FPDFBitmapCreateEx(size.Width, size.Height, 4, pin.AddrOfPinnedObject(), size.Width * 4);
                    if (bitmap is null) throw new InvalidDataException("PDF bitmap allocation failed.");
                    try
                    {
                        fpdfview.FPDFBitmapFillRect(bitmap, 0, 0, size.Width, size.Height, 0xFFFFFFFF);
                        // Render printable annotations. Interactive forms/XFA and editing are outside this read-only preview.
                        fpdfview.FPDF_RenderPageBitmap(bitmap, page, 0, 0, size.Width, size.Height, request.QuarterTurns, 1);
                    }
                    finally { fpdfview.FPDFBitmapDestroy(bitmap); }
                }
                finally { pin.Free(); }
                return new(count, size.Width, size.Height, pixels, 0);
            }
            finally { fpdfview.FPDF_ClosePage(page); }
        }
        finally { fpdfview.FPDF_CloseDocument(document); }
    }
}
