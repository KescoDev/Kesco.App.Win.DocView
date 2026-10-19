using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Owned classic TIFF source guard/index and page-local native sample borrows for admitted TIFF-to-PDF preparation.</summary>
/// <remarks>Constructed lazily by the isolated PDF writer. Source guards survive closed output inspection;
/// each selected-page decoder/block cache is disposed before the next page. Unknown profiles/metadata or
/// retained unsupported Wang layers cannot be silently dropped. Canonical original/edited and new PDF notes
/// use common physical/vector authoring, preserving source creation metadata (DIV-110). Broader
/// profile/orientation/layer conversion is separate from this bounded capability (DIV-109).</remarks>
internal sealed partial class PdfTiffSource : IDisposable
{
    // Only pixel/container/geometry tags plus the separately validated Wang policy are admitted.
    internal static readonly HashSet<ushort> PixelTags =
        [254, 255, 256, 257, 258, 259, 262, 266, 273, 274, 277, 278, 279, 282, 283, 284, 292, 293, 296, 297, 317, 320, 322, 323, 324, 325, 338, 339, 32932];
    private readonly ClassicTiffOutputSource source;

    /// <summary>Acquires a sealed hashed source guard and bounded validated directory chain; failure transfers no ownership.</summary>
    internal PdfTiffSource(NativeOutputSource facts, byte[] buffer, CancellationToken token) => source = ClassicTiffOutputSource.Open(facts, buffer, token);

    /// <summary>Checks native source geometry, physical PDF size, annotation intent and shared ROI pixel budget without decoding.</summary>
    internal static long Validate(NativeOutputPage intent, NativeOutputSource source, bool boundedRows = false)
    {
        var page = intent.Page;
        if (NativeSourceFormat.FromPath(source.FilePath) != "TIF" || page.Tiff is null || page.Pdf is not null || page.Raster is not null)
            throw new UnsupportedDocumentFeaturesException();
        TiffDocumentOutputWriter.ValidateNativeGeometry(page);
        intent.Crop.ValidateWithin(page.Width, page.Height, integralPixels: true);
        long pixels = checked((long)intent.Crop.Width * (long)intent.Crop.Height);
        if (!boundedRows && pixels > PdfRasterSource.MaximumPagePixels)
            throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.RasterPageBudget);
        if (page.DpiX is null || page.DpiY is null ||
            !intent.Edits.IsDefaultOrEmpty && (page.DpiX != page.DpiY || intent.Annotations == NativeAnnotationOutput.Keep && (intent.Crop.FlipX || intent.Crop.FlipY)))
            throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.PhysicalGeometry);
        _ = PdfRasterPageConversion.PhysicalSize(page); return pixels;
    }

    /// <summary>Transfers a private generated native page/proof; the selected native TIFF decoder and its caches end before transfer.</summary>
    internal (FpdfDocumentT Document, NativeOutputPage Intent, PdfRasterSource.PixelProof Proof) Create(NativeOutputPage intent,
        NativeConvertedLayerBudget budget, int? sourceCodePage, CancellationToken token)
    {
        var directory = source.ReadDirectory(intent.Page.SourcePageIndex, token);
        if (directory.Tags.Any(tag => !PixelTags.Contains(tag.Number))) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffMetadata);
        var edits = ResolveLayers(directory, intent, budget, sourceCodePage, token);
        if (!edits.IsDefaultOrEmpty && (intent.Page.DpiX != intent.Page.DpiY || intent.Annotations == NativeAnnotationOutput.Keep && (intent.Crop.FlipX || intent.Crop.FlipY)))
            throw new UnsupportedDocumentFeaturesException();
        var resolved = intent with { Edits = edits, RemovedOrdinals = [], HasModifiedLayers = !edits.IsDefaultOrEmpty };
        using var samples = new TiffNativeSamples(source, intent.Page, directory);
        samples.ValidateBurn(intent.Color);
        samples.ValidatePdfRowWorkingBand(intent.Page, intent.Crop);
        // This callback lends no decoded cache to PDFium: exactly one BGR row is filled in the caller's buffer.
        void ReadRow(int left, int top, int width, Span<byte> row, CancellationToken ct)
        {
            if (row.Length != checked(width * 3)) throw new ArgumentException("Invalid TIFF PDF sample row.");
            Span<byte> pixel = stackalloc byte[4];
            for (int index = 0; index < width; index++)
            {
                if ((index & 4095) == 0) ct.ThrowIfCancellationRequested();
                var raw = NativePixelGeometry.ToRawTiffSource(intent.Page.Tiff!, checked(left + index), top);
                samples.BurnPixel(raw.X, raw.Y, pixel, NativePixelColor.Color, ct);
                pixel[..3].CopyTo(row.Slice(index * 3, 3));
            }
        }
        var created = PdfRasterSource.Create(resolved, ReadRow, token);
        try
        {
            // Original TIFF ordinals were merged/removed before conversion; every retained layer is now a new native PDF note.
            var converted = PdfRasterPageConversion.ConvertIntent(resolved, created.Page);
            return (created.Document, converted, created.Proof);
        }
        catch { fpdfview.FPDF_CloseDocument(created.Document); throw; }
    }

    /// <summary>Releases only the owned sealed source guard/index; no source file is deleted or mutated.</summary>
    public void Dispose() => source.Dispose();
}
