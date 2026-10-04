using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Owned classic TIFF source guard/index and page-local native sample borrows for admitted TIFF-to-PDF preparation.</summary>
/// <remarks>Constructed lazily by the isolated PDF writer. Source guards survive closed output inspection;
/// each selected-page decoder/block cache is disposed before the next page. Unknown profiles/metadata or
/// retained original Wang layers cannot be silently dropped. New PDF notes use the common physical/vector
/// authoring path. This is the first bounded conversion capability (DIV-109), not general TIFF/PDF parity.</remarks>
internal sealed class PdfTiffSource : IDisposable
{
    // Only pixel/container/geometry tags plus the separately validated Wang policy are admitted.
    private static readonly HashSet<ushort> PixelTags =
        [254, 255, 256, 257, 258, 259, 262, 266, 273, 274, 277, 278, 279, 282, 283, 284, 292, 293, 296, 297, 317, 320, 322, 323, 324, 325, 338, 339, 32932];
    private readonly ClassicTiffOutputSource source;

    /// <summary>Acquires a sealed hashed source guard and bounded validated directory chain; failure transfers no ownership.</summary>
    internal PdfTiffSource(NativeOutputSource facts, byte[] buffer, CancellationToken token) => source = ClassicTiffOutputSource.Open(facts, buffer, token);

    /// <summary>Checks native source geometry, physical PDF size, annotation intent and shared ROI pixel budget without decoding.</summary>
    internal static long Validate(NativeOutputPage intent, NativeOutputSource source)
    {
        var page = intent.Page;
        if (NativeSourceFormat.FromPath(source.FilePath) != "TIF" || page.Tiff is not { Orientation: 1 } || page.Pdf is not null || page.Raster is not null)
            throw new UnsupportedDocumentFeaturesException();
        TiffDocumentOutputWriter.ValidateNativeGeometry(page);
        intent.Crop.ValidateWithin(page.Width, page.Height, integralPixels: true);
        long pixels = checked((long)intent.Crop.Width * (long)intent.Crop.Height);
        if (pixels > PdfRasterSource.MaximumPagePixels || page.DpiX is null || page.DpiY is null ||
            !intent.Edits.IsDefaultOrEmpty && (page.DpiX != page.DpiY || intent.Annotations == NativeAnnotationOutput.Keep && (intent.Crop.FlipX || intent.Crop.FlipY) ||
                intent.Edits.Any(edit => edit.SourceOrdinal is not null))) throw new UnsupportedDocumentFeaturesException();
        _ = PdfRasterPageConversion.PhysicalSize(page); return pixels;
    }

    /// <summary>Transfers a private generated native page/proof; the selected native TIFF decoder and its caches end before transfer.</summary>
    internal (FpdfDocumentT Document, NativeOutputPage Intent, PdfRasterSource.PixelProof Proof) Create(NativeOutputPage intent, CancellationToken token)
    {
        var directory = source.ReadDirectory(intent.Page.SourcePageIndex, token);
        if (directory.Tags.Any(tag => !PixelTags.Contains(tag.Number))) throw new UnsupportedDocumentFeaturesException();
        ValidateLayers(directory, intent, token);
        using var samples = new TiffNativeSamples(source, intent.Page, directory);
        samples.ValidateBurn(intent.Color);
        // This callback lends no decoded cache to PDFium: exactly one BGR row is filled in the caller's buffer.
        void ReadRow(int left, int top, int width, Span<byte> row, CancellationToken ct)
        {
            if (row.Length != checked(width * 3)) throw new ArgumentException("Invalid TIFF PDF sample row.");
            Span<byte> pixel = stackalloc byte[4];
            for (int index = 0; index < width; index++)
            {
                if ((index & 4095) == 0) ct.ThrowIfCancellationRequested();
                samples.BurnPixel(checked(left + index), top, pixel, NativePixelColor.Color, ct);
                pixel[..3].CopyTo(row.Slice(index * 3, 3));
            }
        }
        var created = PdfRasterSource.Create(intent, ReadRow, token);
        try
        {
            // Original TIFF ordinals have all been explicitly removed or proven absent; they are not indices in the new PDF.
            var converted = PdfRasterPageConversion.ConvertIntent(intent with { RemovedOrdinals = [] }, created.Page);
            return (created.Document, converted, created.Proof);
        }
        catch { fpdfview.FPDF_CloseDocument(created.Document); throw; }
    }

    /// <summary>Refuses unconverted retained Wang data; explicit whole removal alone does not require decoding that opaque payload.</summary>
    private void ValidateLayers(ClassicTiffOutputSource.Directory directory, NativeOutputPage intent, CancellationToken token)
    {
        if (intent.Annotations == NativeAnnotationOutput.Remove) return;
        var tag = directory.Tags.SingleOrDefault(value => value.Number == 32932);
        if (tag is null)
        {
            if (!intent.RemovedOrdinals.IsDefaultOrEmpty) throw new FileMetadataMismatchException();
            return;
        }
        byte[] data = new byte[checked((int)tag.Bytes)];
        try
        {
            ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, data); token.ThrowIfCancellationRequested();
            var envelope = WangAnnotationEnvelope.TakeOwnership(data);
            if (envelope.Issue != WangAnnotationEnvelopeIssue.None) throw new UnsupportedDocumentFeaturesException();
            if (envelope.Blocks.IsEmpty)
            {
                if (!intent.RemovedOrdinals.IsDefaultOrEmpty) throw new FileMetadataMismatchException();
                return;
            }
            var originals = envelope.Blocks.Where(block => block.Kind == 5).Select(block => block.MarkOrdinal!.Value).ToHashSet();
            if (originals.Count == 0 || intent.RemovedOrdinals.IsDefaultOrEmpty || !originals.SetEquals(intent.RemovedOrdinals))
                throw new UnsupportedDocumentFeaturesException();
        }
        finally { Array.Clear(data); }
    }

    /// <summary>Releases only the owned sealed source guard/index; no source file is deleted or mutated.</summary>
    public void Dispose() => source.Dispose();
}
