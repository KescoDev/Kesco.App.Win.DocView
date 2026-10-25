using System.Collections.Immutable;
using System.Buffers.Binary;
using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Worker-only selected TIFF page preparation by raw chunk copying or bounded sample-preserving physical editing.</summary>
/// <remarks>Source guards remain sealed through closed-output reopen/hash; no full page raster, whole-file byte
/// array or excluded-page chunk enters the new container. Caller owns job/deadline/registered partial cleanup.
/// This native-only preparation does not grant permission, apply DB stamps or confirm B13 persistence. Explicit
/// Gray/BW use the same raw-sample conversion as preview. Supported Wang patches/new marks/explicit ordinal
/// removals preserve unrelated records. Known Wang geometry composes into that same bounded tag rewrite.
/// Alpha/colour-managed conversion, unknown/native-orientation Wang geometry,
/// Foreign PDF Keep layers, heterogeneous TIFF byte order and linked unknown tag graphs remain unsupported.
/// Inserted BMP/JPEG pages share the same tile core as pure raster output. JPEG reuses one bounded decode scratch;
/// TIFF/BMP remain tile/row-based without a complete decoded page. No temporary conversion files.
/// PDF neighbors use the legacy source grid with one bounded native ROI, separate canonical Keep notes
/// or original admitted native-AP Burn and the same generated tile proof. Unknown capabilities are refused.
/// Explicit TIFF Burn composes admitted RGB8 samples and all retained layers in bounded tiles;
/// Preserve refuses precision/alpha/colour-management loss. The caller supplies the portable worker rasterizer.
/// Pixel/tag/codec fidelity and large-file acceptance require the subsequent complete B12 testing phase.</remarks>
public static partial class TiffDocumentOutputWriter
{
    /// <summary>Copies included unchanged raster pages or an exact original source; streams, closes and independently reopens output.</summary>
    public static PreparedNativeOutput Prepare(NativeOutputPlan plan, CancellationToken token = default, IAnnotationRasterizer? rasterizer = null,
        INativeRasterPixelDecoder? rasterPixels = null, IPdfAnnotationAppearance? pdfAppearance = null,
        INativeOutputOverlayRenderer? externalRenderer = null)
    {
        Validate(plan); token.ThrowIfCancellationRequested();
        NativeOutputOverlays.Validate(plan, externalRenderer, token);
        bool passthrough = OriginalPassthrough(plan); var sources = new ClassicTiffOutputSource?[plan.Sources.Length];
        var rasterSources = new IRasterTiffOutputSource?[plan.Sources.Length]; using var scratch = new RasterTiffDecodeBuffer(plan);
        var pdfSources = new PdfTiffOutputSource?[plan.Sources.Length]; var resolved = plan.Pages.ToArray();
        var layerBudget = new NativeConvertedLayerBudget(plan); bool hasPdf = plan.Pages.Any(page => page.Page.Pdf is not null);
        var preflightAppearances = new PdfAnnotationAuthoring.Budget(); var writeAppearances = new PdfAnnotationAuthoring.Budget();
        byte[] buffer = new byte[128 * 1024]; var layouts = new TiffSampleLayout?[plan.Pages.Length];
        var tags = new TagEvidence?[plan.Pages.Length];
        var rasterDigests = new byte[]?[plan.Pages.Length];
        if (hasPdf) fpdfview.FPDF_InitLibrary();
        try
        {
            ClassicTiffOutputSource Borrow(int index) => sources[index] ??= ClassicTiffOutputSource.Open(plan.Sources[index], buffer, token);
            IRasterTiffOutputSource BorrowRaster(int index) => rasterSources[index] ??= RasterTiffOutputSource.Open(plan.Sources[index], buffer, rasterPixels, scratch, token);
            PdfTiffOutputSource BorrowPdf(int index) => pdfSources[index] ??= PdfTiffOutputSource.Open(plan.Sources[index], buffer, pdfAppearance, writeAppearances, token);
            if (passthrough)
            {
                var source = Borrow(0);
                using var output = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length);
                Copy(source.Guard, 0, source.Guard.Length, output, buffer, plan.MaximumBytes, token); output.Flush(true);
            }
            else
            {
                var firstTiff = plan.Pages.FirstOrDefault(page => page.Page.Tiff is not null);
                bool little = firstTiff is null || Borrow(firstTiff.Source).LittleEndian;
                // Admission validates every selected tag/chunk graph before private output creation. Guards keep this second-pass plan stable.
                for (int index = 0; index < plan.Pages.Length; index++)
                {
                    token.ThrowIfCancellationRequested(); var page = plan.Pages[index];
                    if (page.Page.Pdf is not null)
                    {
                        var pdfSource = BorrowPdf(page.Source); var converted = pdfSource.Resolve(page, layerBudget, preflightAppearances, token); resolved[index] = converted;
                        pdfSource.Select(page, converted); layouts[index] = RasterTiffDocumentOutputWriter.ValidateRasterPage(converted);
                        RasterTiffDocumentOutputWriter.Preflight(pdfSource, converted, plan, rasterizer, token);
                        continue;
                    }
                    if (page.Page.Raster is not null)
                    {
                        layouts[index] = RasterTiffDocumentOutputWriter.ValidateRasterPage(page);
                        RasterTiffDocumentOutputWriter.Preflight(BorrowRaster(page.Source), page, plan, rasterizer, token);
                        continue;
                    }
                    var source = Borrow(page.Source);
                    if (source.LittleEndian != little) throw new UnsupportedDocumentFeaturesException();
                    var directory = source.ReadDirectory(page.Page.SourcePageIndex, token);
                    layouts[index] = TiffPhysicalPageEncoder.NeedsEncoding(page)
                        ? TiffPhysicalPageEncoder.Validate(source, directory, page, token)
                        : TiffSampleLayout.ReadSource(source, page.Page.SourcePageIndex);
                    if (page.Annotations == NativeAnnotationOutput.Burn)
                        new TiffBurnAnnotations(source, directory, page, plan, rasterizer, token).Preflight(token);
                    if (WangNativeOutput.NeedsRewrite(page, directory) && page.Annotations == NativeAnnotationOutput.Keep)
                        _ = WangNativeOutput.Prepare(source, directory, page, plan, token);
                }
                using var output = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length);
                var writer = new RawOutput(output, little, plan.MaximumBytes, buffer, token, plan, rasterizer, externalRenderer);
                writer.Header(); long nextPointer = 4;
                for (int index = 0; index < plan.Pages.Length; index++)
                {
                    token.ThrowIfCancellationRequested(); var page = plan.Pages[index];
                    if (page.Page.Pdf is not null)
                    {
                        var source = BorrowPdf(page.Source); source.Select(page, resolved[index]);
                        nextPointer = writer.RasterPage(source, resolved[index], index, plan.Pages.Length, nextPointer, out tags[index], out rasterDigests[index]);
                    }
                    else if (page.Page.Raster is not null)
                        nextPointer = writer.RasterPage(BorrowRaster(page.Source), page, index, plan.Pages.Length, nextPointer, out tags[index], out rasterDigests[index]);
                    else
                    {
                        var source = Borrow(page.Source);
                        nextPointer = writer.Page(source, source.ReadDirectory(page.Page.SourcePageIndex, token), page, layouts[index]!, index, plan.Pages.Length, nextPointer, out tags[index]);
                    }
                }
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested(); return Reopen(plan with { Pages = resolved.ToImmutableArray() }, passthrough, layouts, tags, rasterDigests, buffer, token);
        }
        finally
        {
            try
            {
                foreach (var source in sources) source?.Dispose(); foreach (var source in rasterSources) source?.Dispose();
                foreach (var source in pdfSources) source?.Dispose();
            }
            finally { if (hasPdf) fpdfview.FPDF_DestroyLibrary(); }
        }
    }

    /// <summary>Rejects unsupported geometry/format/layer policy and invalid ownership before source/output IO.</summary>
    private static void Validate(NativeOutputPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Format != "TIF" || plan.Sources.IsDefaultOrEmpty || plan.Sources.Length > NativeOutputProtocol.MaximumSources ||
            plan.Pages.IsDefaultOrEmpty || plan.Pages.Length > short.MaxValue || plan.MaximumBytes is < 1 or > SourcePreparationProtocol.MaximumSourceBytes ||
            !PrivatePath(plan.OutputPath)) throw new ArgumentException("Invalid private TIFF output plan.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
        foreach (var source in plan.Sources)
        {
            if (source is null || !PrivatePath(source.FilePath) || !paths.Add(Path.GetFullPath(source.FilePath)) ||
                source.ExpectedBytes is < 1 or > SourcePreparationProtocol.MaximumSourceBytes || source.ExpectedPages is < 1 or > short.MaxValue ||
                source.Sha256?.Length != 64 || source.Sha256.Any(value => !char.IsAsciiHexDigit(value))) throw new ArgumentException("Invalid private TIFF output source.");
            string? format = NativeSourceFormat.FromPath(source.FilePath);
            if (format is not ("TIF" or "BMP" or "JPG" or "PNG" or "PDF") || format == "BMP" && (source.ExpectedPages != 1 || source.ExpectedBytes < 54) ||
                format is "JPG" or "PNG" && (source.ExpectedPages != 1 || source.ExpectedBytes > NativeRasterDecodeLimits.MaximumEncodedBytes(format)))
                throw new UnsupportedDocumentFeaturesException();
            total += source.ExpectedBytes;
        }
        if (total > 4L * 1024 * 1024 * 1024 || paths.Contains(Path.GetFullPath(plan.OutputPath))) throw new ArgumentException("Invalid TIFF output ownership.");
        int edits = 0, removed = 0; long characters = 0, jpegIncludedBytes = 0, pngIncludedBytes = 0;
        foreach (var page in plan.Pages)
        {
            if (page is null || page.Source < 0 || page.Source >= plan.Sources.Length || page.Page is null ||
                page.Page.SourcePageIndex < 0 || page.Page.SourcePageIndex >= plan.Sources[page.Source].ExpectedPages || page.Crop is null ||
                !Enum.IsDefined(page.Annotations) || !Enum.IsDefined(page.Color)) throw new ArgumentException("Invalid private TIFF output page.");
            string? format = NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath);
            if ((page.Page.Raster is not null ? 1 : 0) + (page.Page.Pdf is not null ? 1 : 0) + (page.Page.Tiff is not null ? 1 : 0) != 1)
                throw new ArgumentException("Ambiguous native TIFF output page.");
            if (page.Page.Pdf is not null)
            {
                if (format != "PDF") throw new ArgumentException("PDF source format mismatch.");
                // TIFF streams/disposes one PDF ROI per page; cumulative work is bounded by the enclosing deadline.
                _ = PdfTiffOutputSource.Validate(page);
            }
            else if (page.Page.Raster is not null)
            {
                if (format is not ("BMP" or "JPG" or "PNG")) throw new ArgumentException("Raster source format mismatch.");
                if (format == "JPG" && (jpegIncludedBytes += plan.Sources[page.Source].ExpectedBytes) > PdfJpegSource.MaximumIncludedBytes)
                    throw new UnsupportedDocumentFeaturesException();
                if (format == "PNG" && (pngIncludedBytes += plan.Sources[page.Source].ExpectedBytes) > NativePngColorAdmission.MaximumIncludedBytes)
                    throw new UnsupportedDocumentFeaturesException();
                _ = RasterTiffDocumentOutputWriter.ValidateRasterPage(page);
            }
            else
            {
                if (format != "TIF" || page.Page.Tiff is null) throw new ArgumentException("TIFF source format mismatch.");
                ValidateNativeGeometry(page.Page); page.Crop.ValidateWithin(page.Page.Width, page.Page.Height, integralPixels: true);
            }
            if (page.QuarterTurns is < 0 or > 3)
                throw new UnsupportedDocumentFeaturesException();
            if (!page.RemovedOrdinals.IsDefaultOrEmpty)
            {
                if (page.RemovedOrdinals.Length > AnnotationInspectionProtocol.MaximumMarks ||
                    page.RemovedOrdinals.Any(value => value is < 0 or >= AnnotationInspectionProtocol.MaximumMarks) ||
                    page.RemovedOrdinals.Distinct().Count() != page.RemovedOrdinals.Length ||
                    (removed += page.RemovedOrdinals.Length) > NativeOutputProtocol.MaximumRemovedOrdinals)
                    throw new ArgumentException("Invalid TIFF removal identities.");
            }
            if (!page.Edits.IsDefaultOrEmpty)
            {
                if (!page.HasModifiedLayers || page.Annotations == NativeAnnotationOutput.Remove || page.Edits.Length > AnnotationInspectionProtocol.MaximumMarks ||
                    (edits += page.Edits.Length) > NativeOutputProtocol.MaximumAnnotationEdits)
                    throw new ArgumentException("Invalid TIFF authoring intent.");
                foreach (var edit in page.Edits)
                {
                    ArgumentNullException.ThrowIfNull(edit); edit.Validate();
                    if ((characters += edit.Characters) > AnnotationInspectionProtocol.MaximumCharacters) throw new UnsupportedDocumentFeaturesException();
                }
            }
        }
        if (plan.SourceCodePage is <= 0 || plan.FirstSaveUnixSeconds is <= 0) throw new ArgumentException("Invalid TIFF annotation preparation profile.");
        RasterTiffDocumentOutputWriter.ValidateRasterAnnotations(plan);
    }

    private static bool PrivatePath(string? path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 2048 && Path.IsPathFullyQualified(path);
    private static bool OriginalPassthrough(NativeOutputPlan plan) => plan.Pages[0].Page.Tiff is not null && plan.Sources.Length == 1 && plan.Pages.Length == plan.Sources[0].ExpectedPages &&
        plan.Pages.Select((page, index) => page.Source == 0 && page.Page.SourcePageIndex == index && page.Annotations == NativeAnnotationOutput.Keep &&
            !WangNativeOutput.HasChanges(page) && !TiffPhysicalPageEncoder.NeedsEncoding(page)).All(value => value);

    /// <summary>Checks native normalized geometry before trusting inverse coordinates; no DPI/extent or orientation is guessed.</summary>
    /// <remarks>Shared by the native TIFF writer and admitted TIFF-to-PDF row bridge after confirming a TIFF fact record.</remarks>
    internal static void ValidateNativeGeometry(NativeEditingPage page)
    {
        var tiff = page.Tiff!;
        if (tiff.RawWidth is < 1 or > 200000 || tiff.RawHeight is < 1 or > 200000 || tiff.Orientation is < 1 or > 8 || tiff.Unit is < 1 or > 3 ||
            tiff.XResolution is { } x && (!double.IsFinite(x) || x <= 0) || tiff.YResolution is { } y && (!double.IsFinite(y) || y <= 0))
            throw new ArgumentException("Invalid TIFF native geometry.");
        double? dx = tiff.Unit == 1 ? null : tiff.Unit == 3 ? tiff.XResolution * 2.54 : tiff.XResolution;
        double? dy = tiff.Unit == 1 ? null : tiff.Unit == 3 ? tiff.YResolution * 2.54 : tiff.YResolution;
        bool transpose = tiff.Orientation >= 5;
        if (page.Width != (transpose ? tiff.RawHeight : tiff.RawWidth) || page.Height != (transpose ? tiff.RawWidth : tiff.RawHeight) ||
            page.DpiX != (transpose ? dy : dx) || page.DpiY != (transpose ? dx : dy)) throw new ArgumentException("Inconsistent normalized TIFF geometry.");
    }

    /// <summary>Copies only one selected payload range, with cancellation and the destination byte limit before every at-most-128 KiB write.</summary>
    private static void Copy(Stream input, long offset, long length, Stream output, byte[] buffer, long maximumBytes, CancellationToken token)
    {
        if (offset < 0 || length < 0 || offset > input.Length - length || output.Position > maximumBytes - length)
            throw new UnsupportedDocumentFeaturesException();
        input.Position = offset;
        while (length > 0)
        {
            token.ThrowIfCancellationRequested(); int count = (int)Math.Min(length, buffer.Length);
            input.ReadExactly(buffer.AsSpan(0, count)); output.Write(buffer.AsSpan(0, count)); length -= count;
        }
    }

    /// <summary>Owns a fresh output read guard/native TIFF until count, exact geometry/DPI/orientation and fingerprint agree.</summary>
    private static PreparedNativeOutput Reopen(NativeOutputPlan plan, bool passthrough, TiffSampleLayout?[] layouts,
        TagEvidence?[] tags, byte[]?[] rasterDigests, byte[] buffer, CancellationToken token)
    {
        using var guard = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (guard.Length is < 8 || guard.Length > plan.MaximumBytes) throw new FileMetadataMismatchException();
        string hash = ClassicTiffOutputSource.Hash(guard, buffer, token);
        if (passthrough && !hash.Equals(plan.Sources[0].Sha256, StringComparison.OrdinalIgnoreCase)) throw new FileMetadataMismatchException();
        using var file = Tiff.Open(plan.OutputPath, "r") ?? throw new InvalidDataException("Prepared TIFF cannot be opened.");
        if (file.NumberOfDirectories() != plan.Pages.Length || !file.SetDirectory(0)) throw new FileMetadataMismatchException();
        var pages = ImmutableArray.CreateBuilder<NativeEditingPage>(plan.Pages.Length);
        for (int index = 0; index < plan.Pages.Length; index++)
        {
            token.ThrowIfCancellationRequested(); var intent = plan.Pages[index];
            var expected = intent.Page.Raster is not null ? RasterTiffDocumentOutputWriter.OutputGeometry(intent) :
                TiffPhysicalPageEncoder.NeedsEncoding(intent) ? TiffPhysicalPageEncoder.OutputGeometry(intent) : intent.Page.Tiff!;
            int width = file.GetField(TiffTag.IMAGEWIDTH)?[0].ToInt() ?? 0, height = file.GetField(TiffTag.IMAGELENGTH)?[0].ToInt() ?? 0;
            int orientation = file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt(), unit = file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt();
            double? x = TiffDensity.Read(file, TiffTag.XRESOLUTION), y = TiffDensity.Read(file, TiffTag.YRESOLUTION);
            var tiff = new NativeTiffPage(width, height, orientation, x, y, unit);
            double? dx = unit == 1 ? null : unit == 3 ? x * 2.54 : x, dy = unit == 1 ? null : unit == 3 ? y * 2.54 : y;
            bool transpose = orientation >= 5;
            var actual = new NativeEditingPage(index, transpose ? height : width, transpose ? width : height,
                transpose ? dy : dx, transpose ? dx : dy, tiff);
            if (tiff != expected || layouts[index] is { } layout && TiffSampleLayout.Read(file) != layout) throw new FileMetadataMismatchException();
            if (rasterDigests[index] is { } digest) VerifyRasterTiles(file, actual, layouts[index]!, digest, token);
            if (tags[index] is { } tag)
            {
                // Direct current-directory offset avoids quadratic tag scans for many edited pages.
                var actualTag = WangTiffTagReader.ReadDirectory(guard, file.CurrentDirOffset(), token);
                if (actualTag is null || actualTag.Length != tag.Bytes || Convert.ToHexString(SHA256.HashData(actualTag)) != tag.Sha256)
                    throw new FileMetadataMismatchException();
            }
            if ((intent.Annotations != NativeAnnotationOutput.Keep || intent.Page.Raster is not null && tags[index] is null) &&
                WangTiffTagReader.ReadDirectory(guard, file.CurrentDirOffset(), token) is not null)
                throw new FileMetadataMismatchException();
            pages.Add(actual);
            if (index < plan.Pages.Length - 1 && !file.ReadDirectory()) throw new FileMetadataMismatchException();
        }
        return new(guard.Length, hash, pages.Count, passthrough, pages.MoveToImmutable());
    }

    /// <summary>Borrows the exclusive output and one copy buffer; writes only selected payloads and its own sorted directory links.</summary>
    private sealed record TagEvidence(int Bytes, string Sha256);

    private sealed partial class RawOutput(Stream output, bool little, long maximum, byte[] buffer, CancellationToken token, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, INativeOutputOverlayRenderer? externalRenderer)
    {
        private sealed record Entry(ushort Tag, ushort Type, uint Count, byte[] Value);
        internal void Header()
        { Write(little ? "II"u8 : "MM"u8); UInt16(42); UInt32(0); }
        private void Write(ReadOnlySpan<byte> value)
        { token.ThrowIfCancellationRequested(); if (output.Position > maximum - value.Length) throw new UnsupportedDocumentFeaturesException(); output.Write(value); }
        private void UInt16(ushort value)
        { Span<byte> bytes = stackalloc byte[2]; Put16(bytes, value); Write(bytes); }
        private void UInt32(uint value)
        {
            Span<byte> bytes = stackalloc byte[4];
            if (little) BinaryPrimitives.WriteUInt32LittleEndian(bytes, value); else BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
            Write(bytes);
        }
        private void Put16(Span<byte> destination, ushort value)
        { if (little) BinaryPrimitives.WriteUInt16LittleEndian(destination, value); else BinaryPrimitives.WriteUInt16BigEndian(destination, value); }
        private byte[] Value(uint value)
        { var bytes = new byte[4]; if (little) BinaryPrimitives.WriteUInt32LittleEndian(bytes, value); else BinaryPrimitives.WriteUInt32BigEndian(bytes, value); return bytes; }
        private void Align() { if ((output.Position & 1) != 0) Write([0]); }
        private byte[] ShortValue(ushort value) { var bytes = new byte[4]; Put16(bytes, value); return bytes; }
        private byte[] ArrayValue(uint[] values)
        {
            if (values.Length == 1) return Value(values[0]);
            Align(); var pointer = Value(checked((uint)output.Position)); foreach (uint value in values) UInt32(value); return pointer;
        }

        /// <summary>Copies one page's chunks/known tag data and rewrites offsets/PageNumber, without including any unselected source range.</summary>
        internal long Page(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, NativeOutputPage intent, TiffSampleLayout outputLayout,
            int page, int count, long previousPointer, out TagEvidence? tagEvidence)
        {
            var rewrittenTag = WangNativeOutput.NeedsRewrite(intent, directory) && intent.Annotations == NativeAnnotationOutput.Keep
                ? WangNativeOutput.Prepare(source, directory, intent, plan, token) : null;
            tagEvidence = rewrittenTag is null ? null : new(rewrittenTag.Length, Convert.ToHexString(SHA256.HashData(rewrittenTag)));
            bool transformed = TiffPhysicalPageEncoder.NeedsEncoding(intent);
            bool annotationBurn = intent.Annotations == NativeAnnotationOutput.Burn;
            bool burn = annotationBurn || NativeOutputOverlays.Has(intent);
            bool monochrome = !burn && NativePixelColorConversion.IsMonochrome(intent.Color);
            bool canonicalGray = transformed && !burn && !monochrome && outputLayout.Bits==8 && outputLayout.Channels==1 && outputLayout.Photometric==1 &&
                TiffGrayJpegCompatibility.IsMislabeled(source,directory);
            var annotations = annotationBurn ? new TiffBurnAnnotations(source, directory, intent, plan, rasterizer, token) : null;
            var encoded = transformed ? TiffPhysicalPageEncoder.Write(source, directory, intent, output, maximum, token, annotations, externalRenderer) : null;
            var offsets = encoded?.Offsets ?? new uint[directory.ChunkOffsets.Length];
            for (int index = 0; !transformed && index < offsets.Length; index++)
            {
                token.ThrowIfCancellationRequested(); Align(); offsets[index] = checked((uint)output.Position);
                Copy(source.Guard, directory.ChunkOffsets[index], directory.ChunkBytes[index], output, buffer, maximum, token);
            }
            var entries = new List<Entry>(directory.Tags.Length + 2);
            foreach (var tag in directory.Tags)
            {
                token.ThrowIfCancellationRequested();
                if (tag.Number is 254 or 297 || tag.Number == directory.OffsetsTag ||
                    transformed && (tag.Number is 256 or 257 or 259 or 266 or 273 or 274 or 278 or 279 or 317 or 322 or 323 or 324 or 325 or 347) ||
                    (monochrome || burn) && (tag.Number is 258 or 262 or 263 or 264 or 265 or 277 or 280 or 281 or 284 or 290 or 291 or 301 or
                        318 or 319 or 320 or 321 or 338 or 339 or 340 or 341 or 342 or 343) ||
                    canonicalGray && (tag.Number is 258 or 262 or 277 or 284 or 339) ||
                    tag.Number == 32932 && (intent.Annotations != NativeAnnotationOutput.Keep || rewrittenTag is not null)) continue;
                byte[] value = new byte[4];
                if (tag.Bytes <= 4) ClassicTiffOutputSource.ReadAt(source.Guard, tag.Position, value.AsSpan(0, (int)tag.Bytes));
                else
                {
                    Align(); value = Value(checked((uint)output.Position));
                    Copy(source.Guard, tag.Position, tag.Bytes, output, buffer, maximum, token);
                }
                ushort number = tag.Number;
                bool transpose = transformed && ((intent.Page.Tiff!.Orientation >= 5) != ((intent.QuarterTurns & 1) != 0));
                if (transpose && (number is 282 or 283)) number = (ushort)(number == 282 ? 283 : 282);
                entries.Add(new(number, tag.Type, tag.Count, value));
            }
            byte[] chunkValue = ArrayValue(offsets);
            entries.Add(new((ushort)(transformed ? 324 : directory.OffsetsTag), 4, (uint)offsets.Length, chunkValue));
            if (encoded is not null)
            {
                entries.Add(new(325, 4, (uint)encoded.Bytes.Length, ArrayValue(encoded.Bytes)));
                entries.Add(new(256, 4, 1, Value((uint)encoded.Width))); entries.Add(new(257, 4, 1, Value((uint)encoded.Height)));
                entries.Add(new(322, 4, 1, Value(TiffPhysicalPageEncoder.TileSize))); entries.Add(new(323, 4, 1, Value(TiffPhysicalPageEncoder.TileSize)));
                entries.Add(new(259, 3, 1, ShortValue(8))); entries.Add(new(266, 3, 1, ShortValue(1)));
                entries.Add(new(274, 3, 1, ShortValue(1))); entries.Add(new(317, 3, 1, ShortValue(1)));
            }
            if (burn)
            {
                Align(); byte[] bitsPointer = Value(checked((uint)output.Position)); UInt16(8); UInt16(8); UInt16(8);
                entries.Add(new(258, 3, 3, bitsPointer)); entries.Add(new(262, 3, 1, ShortValue(2)));
                entries.Add(new(277, 3, 1, ShortValue(3))); entries.Add(new(284, 3, 1, ShortValue(1)));
                entries.Add(new(339, 3, 1, ShortValue(1)));
            }
            else if (monochrome)
            {
                entries.Add(new(258, 3, 1, ShortValue((ushort)(intent.Color == NativePixelColor.BlackWhite ? 1 : 8))));
                entries.Add(new(262, 3, 1, ShortValue(1))); entries.Add(new(277, 3, 1, ShortValue(1)));
                entries.Add(new(284, 3, 1, ShortValue(1))); entries.Add(new(339, 3, 1, ShortValue(1)));
                if (intent.Color == NativePixelColor.BlackWhite) entries.Add(new(263, 3, 1, ShortValue(1)));
            }
            else if (canonicalGray)
            {
                entries.Add(new(258,3,1,ShortValue(8)));entries.Add(new(262,3,1,ShortValue(1)));entries.Add(new(277,3,1,ShortValue(1)));
                entries.Add(new(284,3,1,ShortValue(1)));entries.Add(new(339,3,1,ShortValue(1)));
            }
            if (rewrittenTag is not null)
            {
                Align(); byte[] pointer = Value(checked((uint)output.Position));
                for (int position = 0; position < rewrittenTag.Length; position += buffer.Length)
                    Write(rewrittenTag.AsSpan(position, Math.Min(buffer.Length, rewrittenTag.Length - position)));
                entries.Add(new(32932, directory.Tags.SingleOrDefault(tag => tag.Number == 32932)?.Type ?? 1,
                    (uint)rewrittenTag.Length, pointer));
            }
            return FinishDirectory(entries, page, count, previousPointer);
        }

        /// <summary>Links one complete sorted IFD for either original TIFF or inserted BMP; caller owns payload/chunk evidence.</summary>
        private long FinishDirectory(List<Entry> entries, int page, int count, long previousPointer)
        {
            entries.Add(new(254, 4, 1, Value(2))); // Source SetPageTiffTags sets NewSubfileType.PAGE for rewritten page containers.
            byte[] pageNumber = new byte[4]; Put16(pageNumber, checked((ushort)page)); Put16(pageNumber.AsSpan(2), checked((ushort)count));
            entries.Add(new(297, 3, 2, pageNumber));
            if (entries.Count > ClassicTiffOutputSource.MaximumEntries) throw new UnsupportedDocumentFeaturesException();
            Align(); uint directoryOffset = checked((uint)output.Position);
            UInt16(checked((ushort)entries.Count));
            foreach (var entry in entries.OrderBy(value => value.Tag))
            { UInt16(entry.Tag); UInt16(entry.Type); UInt32(entry.Count); Write(entry.Value); }
            long next = output.Position; UInt32(0); long end = output.Position;
            if (previousPointer < 4 || previousPointer > end - 4) throw new InvalidDataException("Invalid owned directory link.");
            output.Position = previousPointer; UInt32(directoryOffset); output.Position = end; return next;
        }
    }
}
