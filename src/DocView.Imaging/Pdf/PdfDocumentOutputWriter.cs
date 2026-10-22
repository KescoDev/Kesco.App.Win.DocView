using System.Security.Cryptography;
using System.Collections.Immutable;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Worker-only PDF page selection/order/native preparation with exclusive private output and structural reopen.</summary>
/// <remarks>The enclosing worker host/provider owns the job/deadline, source leases and registered partial
/// output cleanup. This synchronous one-shot primitive initializes/destroys PDFium and owns all native/file handles.
/// Never call alongside another PDFium lifetime or on the UI. It modifies no source/archive file and performs no
/// database write. A prepared receipt grants no permissions, contains no actual DB IDs and is not a B13 save.
/// Admitted static AP may be explicitly burned into native page contents; supported DocView notes use a
/// separate vector appearance backend. DB stamps remain a separate capability. JPEG input has an exact-stream/physical-DPI gate;
/// canonical BMP/opaque PNG8 and explicitly cropped/mono JPEG use bounded source-row lossless embedding. Production fidelity
/// is separate; admitted TIFF rows share that path, with an explicit retained-Wang/metadata/profile capability boundary.
/// Explicit native PDF mono uses the shared legacy-grid base rasterizer without flattening Keep notes.
/// Broader raster/profile conversion remains a separate capability.</remarks>
public static class PdfDocumentOutputWriter
{
    /// <summary>Prepares included PDF pages or an exact unchanged source copy, then closes/reopens/hashes the output.</summary>
    /// <remarks>A failed exclusive output remains caller-owned for finite cleanup; no arbitrary file deletion or
    /// automatic retry is attempted here. Source read guards stay alive until independent output inspection ends.</remarks>
    public static PreparedNativeOutput Prepare(NativeOutputPlan plan, CancellationToken token = default, IRasterPageDecoder? rasterDecoder = null,
        IPdfAnnotationAppearance? pdfAppearance = null, INativeOutputOverlayRenderer? externalRenderer = null)
    {
        bool streamingTiff = PdfTiffStreamingWriter.IsCandidate(plan);
        Validate(plan, streamingTiff); token.ThrowIfCancellationRequested();
        NativeOutputOverlays.Validate(plan, externalRenderer, token);
        if (streamingTiff)
        {
            var streamed = PdfTiffStreamingWriter.TryPrepare(plan, token);
            if (streamed is not null) return streamed;
            // Retained Wang layers still use the existing physical/vector authoring path and its bounds.
            Validate(plan);
        }
        bool passthrough = OriginalPassthrough(plan);
        var sources = new Source?[plan.Sources.Length]; var counts = new int[plan.Pages.Length];
        var authored = new ImmutableArray<PdfAnnotationAuthoring.ExpectedLayer>[plan.Pages.Length];
        var rasterProofs = new PdfRasterSource.PixelProof?[plan.Pages.Length];
        var resolved = new NativeOutputPage?[plan.Pages.Length];
        using var scratch = new RasterTiffDecodeBuffer(plan);
        byte[] buffer = new byte[128 * 1024];
        fpdfview.FPDF_InitLibrary();
        try
        {
            Source Borrow(int index) => sources[index] ??= Source.Open(plan.Sources[index], buffer, token, passthrough,
                plan.Pages.First(page => page.Source == index).Page, rasterDecoder, scratch);
            if (passthrough)
            {
                var source = Borrow(0);
                using var output = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length);
                source.Guard.Position = 0;
                long copied = 0;
                while (true)
                {
                    token.ThrowIfCancellationRequested(); int read = source.Guard.Read(buffer); if (read == 0) break;
                    if (read > plan.MaximumBytes - copied) throw new UnsupportedDocumentFeaturesException();
                    output.Write(buffer.AsSpan(0, read)); copied += read;
                }
                if (copied != source.Guard.Length) throw new FileMetadataMismatchException();
                output.Flush(flushToDisk: true);
            }
            else WritePages(plan, Borrow, counts, authored, rasterProofs, resolved, pdfAppearance, externalRenderer, token);
            token.ThrowIfCancellationRequested();
            return Reopen(plan, counts, authored, rasterProofs, resolved, passthrough, buffer, token);
        }
        finally
        {
            foreach (var source in sources) source?.Dispose();
            fpdfview.FPDF_DestroyLibrary();
        }
    }

    /// <summary>Validates the whole immutable intent before private file creation/native source access.</summary>
    private static void Validate(NativeOutputPlan plan, bool streamingTiff = false)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Format != "PDF" || plan.Sources.IsDefaultOrEmpty || plan.Sources.Length > 16 || plan.Pages.IsDefaultOrEmpty || plan.Pages.Length > SourcePreparationProtocol.MaximumPages ||
            plan.MaximumBytes is < 1 or > 4L * 1024 * 1024 * 1024 || !PrivatePath(plan.OutputPath)) throw new ArgumentException("Invalid private PDF output plan.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
        foreach (var source in plan.Sources)
        {
            if (source is null || !PrivatePath(source.FilePath) || !paths.Add(Path.GetFullPath(source.FilePath)) ||
                source.ExpectedBytes is < 1 or > SourcePreparationProtocol.MaximumSourceBytes || source.ExpectedPages is < 1 or > SourcePreparationProtocol.MaximumPages ||
                source.Sha256?.Length != 64 || source.Sha256.Any(character => !Uri.IsHexDigit(character))) throw new ArgumentException("Invalid private PDF output source.");
            total += source.ExpectedBytes;
        }
        if (total > 4L * 1024 * 1024 * 1024 || paths.Contains(Path.GetFullPath(plan.OutputPath))) throw new ArgumentException("Invalid private PDF output ownership.");
        long removedOrdinals = 0, jpegBytes = 0, generatedPixels = 0, pngBytes = 0, editCount = 0, editCharacters = 0;
        foreach (var page in plan.Pages)
        {
            if (page is null || page.Source < 0 || page.Source >= plan.Sources.Length || page.Page is null ||
                (page.Page.Pdf is null ? 0 : 1) + (page.Page.Raster is null ? 0 : 1) + (page.Page.Tiff is null ? 0 : 1) != 1 ||
                page.Page.SourcePageIndex < 0 || page.Page.SourcePageIndex >= plan.Sources[page.Source].ExpectedPages || page.Crop is null ||
                page.QuarterTurns is < 0 or > 3 || !Enum.IsDefined(page.Annotations) || !Enum.IsDefined(page.Color)) throw new ArgumentException("Invalid private PDF output page.");
            if (page.Page.Raster is not null)
            {
                var source = plan.Sources[page.Source];
                string? format = NativeSourceFormat.FromPath(source.FilePath);
                if (format == "JPG")
                {
                    jpegBytes += source.ExpectedBytes;
                    if (jpegBytes > PdfJpegSource.MaximumIncludedBytes) throw new UnsupportedDocumentFeaturesException();
                }
                if (format == "JPG" && !PdfRasterSource.RequiresSamples(page)) PdfJpegSource.Validate(page, source);
                else
                {
                    generatedPixels += PdfRasterSource.Validate(page, source);
                    if (NativeSourceFormat.FromPath(source.FilePath) == "PNG") pngBytes += source.ExpectedBytes;
                    if (generatedPixels > PdfRasterSource.MaximumIncludedPixels || pngBytes > NativePngColorAdmission.MaximumIncludedBytes)
                        throw new UnsupportedDocumentFeaturesException();
                }
            }
            else if (page.Page.Tiff is not null)
            {
                generatedPixels += PdfTiffSource.Validate(page, plan.Sources[page.Source], streamingTiff);
                if (!streamingTiff && generatedPixels > PdfRasterSource.MaximumIncludedPixels)
                    throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.RasterDocumentBudget);
            }
            else if (NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath) != "PDF" || PdfSourceGeometry.TryCreate(page.Page) is null)
                throw new UnsupportedDocumentFeaturesException();
            page.Crop.ValidateWithin(page.Page.Width, page.Page.Height, integralPixels: false);
            if (page.Page.Pdf is not null && NativePixelColorConversion.IsMonochrome(page.Color))
            {
                generatedPixels += PdfMonochromePage.PixelCount(page.Page, page.Crop);
                if (generatedPixels > PdfRasterSource.MaximumIncludedPixels) throw new UnsupportedDocumentFeaturesException();
            }
            if (page.HasModifiedLayers && page.Edits.IsDefaultOrEmpty && page.Annotations != NativeAnnotationOutput.Remove)
                throw new UnsupportedDocumentFeaturesException();
            if (!page.RemovedOrdinals.IsDefault && (page.RemovedOrdinals.Length > AnnotationInspectionProtocol.MaximumMarks ||
                page.RemovedOrdinals.Any(value => value is < 0 or >= AnnotationInspectionProtocol.MaximumMarks) ||
                page.RemovedOrdinals.Distinct().Count() != page.RemovedOrdinals.Length)) throw new ArgumentException("Invalid explicit PDF layer removal.");
            removedOrdinals += page.RemovedOrdinals.IsDefault ? 0 : page.RemovedOrdinals.Length;
            if (removedOrdinals > NativeOutputProtocol.MaximumRemovedOrdinals) throw new UnsupportedDocumentFeaturesException();
            if (!page.Edits.IsDefaultOrEmpty)
            {
                if (!page.HasModifiedLayers || page.Annotations == NativeAnnotationOutput.Remove || page.Edits.Length > AnnotationInspectionProtocol.MaximumMarks)
                    throw new ArgumentException("Invalid PDF annotation edit policy.");
                var targets = new HashSet<int>();
                foreach (var edit in page.Edits)
                {
                    edit.Validate(); editCharacters += edit.Characters; editCount++;
                    if (edit.SourceOrdinal is { } ordinal && (!targets.Add(ordinal) || !page.RemovedOrdinals.IsDefault && page.RemovedOrdinals.Contains(ordinal)))
                        throw new ArgumentException("Ambiguous PDF annotation edit target.");
                }
                if (editCount > NativeOutputProtocol.MaximumAnnotationEdits || editCharacters > AnnotationInspectionProtocol.MaximumCharacters)
                    throw new UnsupportedDocumentFeaturesException();
            }
        }
    }

    private static bool PrivatePath(string? path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 2048 && Path.IsPathFullyQualified(path);

    /// <summary>Preserves the exact whole original only when every included output fact requests unchanged content.</summary>
    private static bool OriginalPassthrough(NativeOutputPlan plan) => plan.Sources.Length == 1 && plan.Pages.Length == plan.Sources[0].ExpectedPages &&
        plan.Pages.Select((page, index) => page.Page.Pdf is not null && page.Source == 0 && page.Page.SourcePageIndex == index && page.QuarterTurns == 0 &&
            !page.Crop.FlipX && !page.Crop.FlipY && page.Crop.X == 0 && page.Crop.Y == 0 && page.Crop.Width == page.Page.Width && page.Crop.Height == page.Page.Height &&
            page.Annotations == NativeAnnotationOutput.Keep && page.RemovedOrdinals.IsDefaultOrEmpty && !page.HasModifiedLayers &&
            !NativePixelColorConversion.IsMonochrome(page.Color) && !NativeOutputOverlays.Has(page)).All(value => value);

    /// <summary>Uses per-page temporary ownership to prevent native pattern edits from changing shared source/neighbor resources.</summary>
    private static void WritePages(NativeOutputPlan plan, Func<int, Source> borrow, int[] counts,
        ImmutableArray<PdfAnnotationAuthoring.ExpectedLayer>[] authored,
        PdfRasterSource.PixelProof?[] rasterProofs,
        NativeOutputPage?[] resolved,
        IPdfAnnotationAppearance? pdfAppearance, INativeOutputOverlayRenderer? externalRenderer, CancellationToken token)
    {
        var appearanceBudget = new PdfAnnotationAuthoring.Budget();
        var layerBudget = new NativeConvertedLayerBudget(plan);
        var outputDocument = fpdf_edit.FPDF_CreateNewDocument() ?? throw new IOException("Native PDF output allocation failed.");
        try
        {
            for (int index = 0; index < plan.Pages.Length; index++)
            {
                token.ThrowIfCancellationRequested(); var original = plan.Pages[index]; var source = borrow(original.Source);
                using var selected = source.Select(original, layerBudget, plan.SourceCodePage, token); var intent = selected.Intent;
                resolved[index] = intent;
                rasterProofs[index] = selected.Proof;
                int sourceLayers = ConfirmSourcePage(selected.Document, intent.Page);
                var onePage = fpdf_edit.FPDF_CreateNewDocument() ?? throw new IOException("Native PDF page allocation failed.");
                try
                {
                    int sourceIndex = intent.Page.SourcePageIndex;
                    if (fpdf_ppo.FPDF_ImportPagesByIndex(onePage, selected.Document, ref sourceIndex, 1, 0) == 0)
                        throw new IOException("Native PDF page import failed.");
                    if (original.Page.Pdf is not null && NativePixelColorConversion.IsMonochrome(intent.Color))
                    {
                        var page = fpdfview.FPDF_LoadPage(onePage, 0) ?? throw new IOException("Imported mono PDF page missing.");
                        try { rasterProofs[index] = PdfMonochromePage.Apply(onePage, page, intent.Page, intent.Crop, intent.Color, token); }
                        finally { fpdfview.FPDF_ClosePage(page); }
                    }
                    counts[index] = ApplyLayers(onePage, intent, sourceLayers, pdfAppearance, appearanceBudget, token, out authored[index]);
                    if (intent.Annotations == NativeAnnotationOutput.Burn && counts[index] > 0)
                    {
                        PdfAnnotationBurn.Apply(onePage, counts[index], token);
                        counts[index] = 0;
                    }
                    PdfExternalOverlays.Apply(onePage, intent, externalRenderer, appearanceBudget, token);
                    PdfNativePageEditing.Apply(onePage, intent.Page, intent.Crop, intent.QuarterTurns, token);
                    int first = 0;
                    if (fpdf_ppo.FPDF_ImportPagesByIndex(outputDocument, onePage, ref first, 1, index) == 0)
                        throw new IOException("Native prepared page import failed.");
                }
                finally { fpdfview.FPDF_CloseDocument(onePage); }
            }
            using var destination = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024);
            _ = PdfNativeSerializer.Write(outputDocument, destination, plan.MaximumBytes, token); destination.Flush(flushToDisk: true);
        }
        finally { fpdfview.FPDF_CloseDocument(outputDocument); }
    }

    /// <summary>Rechecks prepared source semantics/ordinal layer counts before importing or mutating its private copy.</summary>
    private static int ConfirmSourcePage(FpdfDocumentT document, NativeEditingPage expected)
    {
        var page = fpdfview.FPDF_LoadPage(document, expected.SourcePageIndex) ?? throw new FileMetadataMismatchException();
        try
        {
            if (PdfNativeGeometry.Read(page) != expected.Pdf || fpdfview.FPDF_GetPageWidthF(page) != expected.Width ||
                fpdfview.FPDF_GetPageHeightF(page) != expected.Height) throw new FileMetadataMismatchException();
            int count = fpdf_annot.FPDFPageGetAnnotCount(page);
            if (count is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
            return count;
        }
        finally { fpdfview.FPDF_ClosePage(page); }
    }

    /// <summary>Authors retained notes and removes only explicit original ordinals on an owned private PDF page.</summary>
    /// <remarks>Shared by PDF output and PDF-to-TIFF native Burn; callers own/discard the isolated document,
    /// appearance budget and external deadline. No source mutation or permission decision occurs here.
    /// Descending removals keep original ordinals stable; authored evidence belongs to closed PDF verification.</remarks>
    internal static int ApplyLayers(FpdfDocumentT onePage, NativeOutputPage intent, int sourceLayers,
        IPdfAnnotationAppearance? pdfAppearance, PdfAnnotationAuthoring.Budget appearanceBudget, CancellationToken token,
        out ImmutableArray<PdfAnnotationAuthoring.ExpectedLayer> authored)
    {
        authored = [];
        var page = fpdfview.FPDF_LoadPage(onePage, 0) ?? throw new IOException("Imported native PDF page missing.");
        try
        {
            int count = fpdf_annot.FPDFPageGetAnnotCount(page);
            if (count is < 0 or > AnnotationInspectionProtocol.MaximumMarks) throw new UnsupportedDocumentFeaturesException();
            if (count != sourceLayers) throw new FileMetadataMismatchException();
            if (!intent.RemovedOrdinals.IsDefault && intent.RemovedOrdinals.Any(value => value >= count)) throw new FileMetadataMismatchException();
            if (intent.Annotations != NativeAnnotationOutput.Remove)
                authored = PdfAnnotationAuthoring.Apply(onePage, page, intent.Page, intent.Edits, pdfAppearance, appearanceBudget, token);
            int[] removed = intent.Annotations == NativeAnnotationOutput.Remove ? Enumerable.Range(0, count).Reverse().ToArray() :
                intent.RemovedOrdinals.IsDefaultOrEmpty ? [] : intent.RemovedOrdinals.OrderDescending().ToArray();
            foreach (int ordinal in removed)
            {
                token.ThrowIfCancellationRequested();
                if (fpdf_annot.FPDFPageRemoveAnnot(page, ordinal) == 0) throw new IOException("Native PDF layer removal failed.");
            }
            int retained = count - removed.Length + (intent.Edits.IsDefaultOrEmpty ? 0 : intent.Edits.Count(edit => edit.SourceOrdinal is null));
            if (fpdf_annot.FPDFPageGetAnnotCount(page) != retained) throw new IOException("Native PDF layer count disagrees.");
            return retained;
        }
        finally { fpdfview.FPDF_ClosePage(page); }
    }

    /// <summary>Requires independently readable closed output, ordered dimensions/layer counts and its actual fingerprint.</summary>
    private static PreparedNativeOutput Reopen(NativeOutputPlan plan, int[] counts,
        ImmutableArray<PdfAnnotationAuthoring.ExpectedLayer>[] authored, PdfRasterSource.PixelProof?[] rasterProofs,
        NativeOutputPage?[] resolved, bool passthrough, byte[] buffer, CancellationToken token)
    {
        using var guard = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (guard.Length is <= 0 || guard.Length > plan.MaximumBytes) throw new IOException("Invalid prepared PDF output length.");
        string sha256 = Hash(guard, buffer, token);
        if (passthrough && !StringComparer.OrdinalIgnoreCase.Equals(sha256, plan.Sources[0].Sha256)) throw new FileMetadataMismatchException();
        var document = fpdfview.FPDF_LoadDocument(plan.OutputPath, null) ?? throw new IOException("Prepared PDF cannot be reopened.");
        var metadata = ImmutableArray.CreateBuilder<NativeEditingPage>(plan.Pages.Length);
        try
        {
            if (fpdfview.FPDF_GetPageCount(document) != plan.Pages.Length) throw new IOException("Prepared PDF page count disagrees.");
            for (int index = 0; index < plan.Pages.Length; index++)
            {
                token.ThrowIfCancellationRequested(); var intent = plan.Pages[index];
                var page = fpdfview.FPDF_LoadPage(document, index) ?? throw new IOException("Prepared PDF page missing.");
                try
                {
                    double width = intent.Crop.Width, height = intent.Crop.Height;
                    if (intent.Page.Pdf is null)
                        (width, height) = (width * 72 / intent.Page.DpiX!.Value, height * 72 / intent.Page.DpiY!.Value);
                    if (intent.QuarterTurns % 2 != 0) (width, height) = (height, width);
                    if (!PdfSourceGeometry.NearlyEqual(width, fpdfview.FPDF_GetPageWidthF(page)) || !PdfSourceGeometry.NearlyEqual(height, fpdfview.FPDF_GetPageHeightF(page)) ||
                        !passthrough && fpdf_annot.FPDFPageGetAnnotCount(page) != counts[index]) throw new IOException("Prepared PDF page facts disagree.");
                    if (intent.Page.Pdf is null)
                    {
                        if (PdfNativeGeometry.Read(page).QuarterTurns != intent.QuarterTurns) throw new IOException("Prepared raster rotation differs.");
                        if (rasterProofs[index] is { } proof) PdfRasterSource.Verify(page, proof, token, intent.Annotations == NativeAnnotationOutput.Burn, NativeOutputOverlays.Has(intent));
                        else if (intent.Page.Raster is { } raster && NativeSourceFormat.FromPath(plan.Sources[intent.Source].FilePath) == "JPG")
                            PdfJpegSource.Verify(page, plan.Sources[intent.Source], raster, token, intent.Annotations == NativeAnnotationOutput.Burn, NativeOutputOverlays.Has(intent));
                        else throw new IOException("Prepared raster PDF sample evidence is missing.");
                    }
                    else if (NativePixelColorConversion.IsMonochrome(intent.Color))
                    {
                        int expectedRotation = intent.Crop.FlipX || intent.Crop.FlipY ? intent.QuarterTurns :
                            (intent.Page.Pdf!.QuarterTurns + intent.QuarterTurns) % 4;
                        if (PdfNativeGeometry.Read(page).QuarterTurns != expectedRotation || rasterProofs[index] is not { } proof)
                            throw new IOException("Prepared mono PDF evidence differs.");
                        PdfRasterSource.Verify(page, proof, token, intent.Annotations == NativeAnnotationOutput.Burn, NativeOutputOverlays.Has(intent));
                    }
                    var layers = resolved[index] ?? intent;
                    if (layers.Annotations == NativeAnnotationOutput.Keep && !layers.Edits.IsDefaultOrEmpty)
                        VerifyEditedLayers(page, layers, authored[index], token);
                    metadata.Add(new(index, fpdfview.FPDF_GetPageWidthF(page), fpdfview.FPDF_GetPageHeightF(page), 72, 72,
                        Pdf: PdfNativeGeometry.Read(page)));
                }
                finally { fpdfview.FPDF_ClosePage(page); }
            }
        }
        finally { fpdfview.FPDF_CloseDocument(document); }
        token.ThrowIfCancellationRequested(); return new(guard.Length, sha256, plan.Pages.Length, passthrough, metadata.MoveToImmutable());
    }

    /// <summary>Maps original edit identities through explicit removals and checks saved metadata/AP in the reopened PDF.</summary>
    private static void VerifyEditedLayers(FpdfPageT page, NativeOutputPage intent,
        ImmutableArray<PdfAnnotationAuthoring.ExpectedLayer> expected, CancellationToken token)
    {
        int[] removed = intent.RemovedOrdinals.IsDefaultOrEmpty ? [] : intent.RemovedOrdinals.Order().ToArray();
        if (expected.IsDefault || expected.Length != intent.Edits.Length) throw new FileMetadataMismatchException();
        foreach (var layer in expected)
        {
            token.ThrowIfCancellationRequested();
            int ordinal = layer.Ordinal - removed.Count(value => value < layer.Ordinal);
            var annotation = fpdf_annot.FPDFPageGetAnnot(page, ordinal) ?? throw new FileMetadataMismatchException();
            try { PdfEditableAnnotation.Verify(annotation, layer.Edit, layer.NativeBounds, layer.NativeQuarterTurns); }
            finally { fpdf_annot.FPDFPageCloseAnnot(annotation); }
        }
    }

    /// <summary>Computes physical evidence with the one reused bounded buffer, never storing/logging document bytes.</summary>
    private static string Hash(FileStream source, byte[] buffer, CancellationToken token)
    {
        source.Position = 0; using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (true) { token.ThrowIfCancellationRequested(); int read = source.Read(buffer); if (read == 0) break; hash.AppendData(buffer.AsSpan(0, read)); }
        token.ThrowIfCancellationRequested(); return Convert.ToHexString(hash.GetHashAndReset());
    }

    /// <summary>Owns a guarded PDF/JPEG document, raster row adapter or indexed TIFF source through closed output inspection.</summary>
    private sealed class Source(FileStream? guard, FpdfDocumentT? document, NativeEditingPage? originalPage = null,
        NativeEditingPage? convertedPage = null, IRasterTiffOutputSource? raster = null,
        INativeRasterPixelDecoder? jpegPixels = null, RasterTiffDecodeBuffer? jpegScratch = null, PdfTiffSource? tiff = null) : IDisposable
    {
        internal FileStream Guard => guard ?? throw new InvalidOperationException("Row-based source has no passthrough guard.");

        /// <summary>Lends a native PDF/JPEG page or transfers one temporary cropped raster/TIFF page to the sequential writer.</summary>
        internal SelectedPage Select(NativeOutputPage intent, NativeConvertedLayerBudget budget, int? sourceCodePage, CancellationToken token)
        {
            if (tiff is not null)
            {
                var created = tiff.Create(intent, budget, sourceCodePage, token);
                return new(created.Document, created.Intent, created.Proof, ownsDocument: true);
            }
            bool decodedJpeg = convertedPage is not null && PdfRasterSource.RequiresSamples(intent);
            if (decodedJpeg && raster is null)
                raster = DecodedRasterNativeSource.Borrow(Guard, "JPG", jpegPixels ?? throw new UnsupportedDocumentFeaturesException(),
                    jpegScratch ?? throw new InvalidOperationException("JPEG decode scratch ownership is missing."), token);
            if (raster is not null && (convertedPage is null || decodedJpeg))
            {
                var created = PdfRasterSource.Create(raster, intent, token);
                try { return new(created.Document, PdfRasterPageConversion.ConvertIntent(intent, created.Page), created.Proof, ownsDocument: true); }
                catch { fpdfview.FPDF_CloseDocument(created.Document); throw; }
            }
            if (document is null) throw new InvalidOperationException("Native PDF source ownership is missing.");
            if (convertedPage is not null)
            {
                if (intent.Page != originalPage) throw new FileMetadataMismatchException();
                intent = PdfRasterPageConversion.ConvertIntent(intent, convertedPage);
            }
            return new(document, intent);
        }
        /// <summary>Acquires one source on first use, preserving both native/read ownership until preparation ends.</summary>
        /// <remarks>All failures release partial ownership. Modified crypto/form containers are refused; an exact
        /// unchanged whole-source passthrough preserves their bytes but never grants write permission (DIV-088).</remarks>
        internal static Source Open(NativeOutputSource descriptor, byte[] buffer, CancellationToken token, bool passthrough,
            NativeEditingPage expected, IRasterPageDecoder? rasterDecoder, RasterTiffDecodeBuffer scratch)
        {
            if (expected.Tiff is not null) return new(null, null, tiff: new(descriptor, buffer, token));
            if (expected.Raster is not null && NativeSourceFormat.FromPath(descriptor.FilePath) is "BMP" or "PNG")
            {
                var raster = RasterTiffOutputSource.Open(descriptor, buffer, rasterDecoder as INativeRasterPixelDecoder, scratch, token);
                try { raster.Confirm(expected); return new(null, null, raster: raster); }
                catch { raster.Dispose(); throw; }
            }
            var guard = File.Open(descriptor.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read); FpdfDocumentT? document = null;
            try
            {
                if (guard.Length != descriptor.ExpectedBytes || !StringComparer.OrdinalIgnoreCase.Equals(Hash(guard, buffer, token), descriptor.Sha256))
                    throw new FileMetadataMismatchException();
                if (expected.Raster is not null)
                {
                    var created = PdfJpegSource.Create(guard, descriptor.FilePath, expected,
                        rasterDecoder ?? throw new UnsupportedDocumentFeaturesException(), token);
                    document = created.Document; return new(guard, document, expected, created.Page,
                        jpegPixels: rasterDecoder as INativeRasterPixelDecoder, jpegScratch: scratch);
                }
                document = fpdfview.FPDF_LoadDocument(descriptor.FilePath, null) ?? throw new InvalidDataException("Native PDF source cannot be opened.");
                if (fpdfview.FPDF_GetPageCount(document) != descriptor.ExpectedPages) throw new FileMetadataMismatchException();
                if (!passthrough && (fpdf_formfill.FPDF_GetFormType(document) != 0 || fpdf_signature.FPDF_GetSignatureCount(document) != 0 ||
                    fpdfview.FPDF_GetSecurityHandlerRevision(document) >= 0)) throw new UnsupportedDocumentFeaturesException();
                token.ThrowIfCancellationRequested();
                return new(guard, document);
            }
            catch { if (document is not null) fpdfview.FPDF_CloseDocument(document); guard.Dispose(); throw; }
        }
        /// <summary>Releases the native document before allowing its guarded file to be retired by the caller.</summary>
        public void Dispose() { if (document is not null) fpdfview.FPDF_CloseDocument(document); raster?.Dispose(); tiff?.Dispose(); guard?.Dispose(); }
    }

    /// <summary>One sequential import borrow; generated cropped raster documents are destroyed after the page is copied.</summary>
    private sealed class SelectedPage(FpdfDocumentT document, NativeOutputPage intent,
        PdfRasterSource.PixelProof? proof = null, bool ownsDocument = false) : IDisposable
    {
        internal FpdfDocumentT Document => document;
        internal NativeOutputPage Intent => intent;
        internal PdfRasterSource.PixelProof? Proof => proof;
        /// <summary>Releases only a transferred generated page; cached original source documents retain their writer owner.</summary>
        public void Dispose() { if (ownsDocument) fpdfview.FPDF_CloseDocument(document); }
    }
}
