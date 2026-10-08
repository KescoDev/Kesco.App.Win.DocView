using System.Diagnostics;
using System.IO;
using System.Reflection;
using DocView.Imaging;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.EditorPerf.Measurement;

/// <summary>Benchmark-local PDF metadata experiments under the unchanged 512 MiB decoder job, without source copying.</summary>
internal static class PdfMetadataExperiment
{
    internal static async Task RunAsync(string root)
    {
        using var journal = new Journal(root, "pdf-meta");
        string path = Path.Combine(root, "corpus", "mega-8.pdf");
        using var seal = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var readGeometry = typeof(PageDecoder).Assembly.GetType("DocView.Imaging.PdfNativeGeometry", true)!.GetMethod("Read", BindingFlags.Static | BindingFlags.Public)!;
        fpdfview.FPDF_InitLibrary();
        try
        {
            for (int repeat = 0; repeat < 3; repeat++)
            {
                await journal.MeasureAsync("mega-8.pdf", "local-pdf-dimensions-without-load-page", repeat, () =>
                {
                    var doc = fpdfview.FPDF_LoadDocument(path, null) ?? throw new InvalidDataException();
                    try
                    {
                        if (fpdfview.FPDF_GetPageCount(doc) != 8) throw new InvalidDataException();
                        for (int page = 0; page < 8; page++)
                        { double width = 0, height = 0; if (fpdfview.FPDF_GetPageSizeByIndex(doc, page, ref width, ref height) == 0 || width != 600 || height != 800) throw new InvalidDataException(); }
                    }
                    finally { fpdfview.FPDF_CloseDocument(doc); }
                    return Task.FromResult<PageFrame?>(null);
                });
                await journal.MeasureAsync("mega-8.pdf", "local-pdf-reopen-per-page-exact-baseline-geometry", repeat, () =>
                {
                    for (int index = 0; index < 8; index++)
                    {
                        var doc = fpdfview.FPDF_LoadDocument(path, null) ?? throw new InvalidDataException();
                        try
                        {
                            var page = fpdfview.FPDF_LoadPage(doc, index) ?? throw new InvalidDataException();
                            try
                            {
                                if (fpdfview.FPDF_GetPageWidthF(page) != 600 || fpdfview.FPDF_GetPageHeightF(page) != 800) throw new InvalidDataException();
                                var geometry = (NativePdfPage)readGeometry.Invoke(null, [page])!;
                                if (geometry.QuarterTurns != 0 || geometry.EffectiveBox.Left != 0 || geometry.EffectiveBox.Bottom != 0 || geometry.EffectiveBox.Right != 600 || geometry.EffectiveBox.Top != 800) throw new InvalidDataException();
                            }
                            finally { fpdfview.FPDF_ClosePage(page); }
                        }
                        finally { fpdfview.FPDF_CloseDocument(doc); }
                    }
                    return Task.FromResult<PageFrame?>(null);
                });
            }
        }
        finally { fpdfview.FPDF_DestroyLibrary(); }
    }
}
