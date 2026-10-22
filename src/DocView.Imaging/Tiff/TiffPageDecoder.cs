using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Read-only TIFF rendition using bounded caching and coverage grayscale/bilinear color display resampling.</summary>
/// <remarks>
/// Called only by PageDecoder inside the worker. Never allocates a whole multi-page document.
/// LibTiff RGBA conversion matches legacy's 8-bit display path; ICC/color-managed editing is not claimed.
/// Handles TIFF orientations 1–8 before the requested view rotation. Buffers and Tiff handle are request-owned.
/// </remarks>
internal static class TiffPageDecoder
{
    /// <summary>Decodes a requested directory in source order, then transforms the bounded display frame without rewriting tags on disk.</summary>
    internal static PageFrame Render(PageRequest request, IAnnotationRasterizer? annotationRasterizer, AnnotationRenderPlan? preview,
        IPreviewPixelAccelerator? accelerator = null, INativeRasterPixelDecoder? rasterPixels = null, SourceSnapshotStream? snapshot = null,
        TiffPreviewDirectories? directories = null)
    {
        using var timing = TiffDiagnostics.Measure("TransformResampleWithDecode", inclusive: true);
        using var file = (snapshot is null ? Tiff.Open(request.FilePath, "r") :
            Tiff.ClientOpen("DocView-memory-source", "r", snapshot.CreateReader(), new TiffStream())) ?? throw PageReadFailure.Invalid("TiffOpen", "CodecOpenRejected");
        using var tagSource = snapshot is null ? (Stream)File.Open(request.FilePath, FileMode.Open, FileAccess.Read, FileShare.Read) : snapshot.CreateReader();
        int count;
        if (request.Snapshot is { } source && directories is not null) count = directories.Select(file, source, tagSource, request.PageIndex, request.ExpectedPages);
        else
        {
            count = file.NumberOfDirectories();
            if (snapshot is not null && count > 0 && request.ExpectedPages > 0 && request.ExpectedPages != count)
                throw new FileMetadataMismatchException()
                { Diagnostic = new("SourceMetadata", "PageCountMismatch", Expected: request.ExpectedPages, Actual: count) };
            if (request.PageIndex >= count || request.PageIndex > short.MaxValue || !file.SetDirectory((short)request.PageIndex))
                throw new ArgumentOutOfRangeException(nameof(request.PageIndex));
        }
        // Read the selected raw tag with a byte limit before typed decoding; no global tag extender
        // or native GetField allocation of an unchecked annotation payload.
        TiffDiagnostics.CaptureStructure(tagSource, request.PageIndex, file.CurrentDirOffset());
        byte[]? annotationTag;
        try { annotationTag = request.Purpose == PageRenderPurpose.Thumbnail || preview?.Mode == "Hidden" ? null : WangTiffTagReader.ReadDirectory(tagSource, file.CurrentDirOffset()); }
        catch (InvalidDataException error)
        {
            if (error.Data[PageFailureDiagnostic.ExceptionDataKey] is not PageFailureDiagnostic)
                error.Data[PageFailureDiagnostic.ExceptionDataKey] = new PageFailureDiagnostic("TiffAnnotationTag", "InvalidDirectoryOrTagBounds");
            throw;
        }
        WangAnnotationValues? annotations = null;
        if (request.Purpose != PageRenderPurpose.Thumbnail && preview?.Mode != "Hidden" && (annotationTag is not null || preview is { HasModifiedLayers: true }))
        {
            if (annotationRasterizer is null) throw WangReadFailure.Refuse("TiffAnnotations", "RasterizerUnavailable");
            annotations = WangAnnotationValueReader.Read(WangAnnotationEnvelope.TakeOwnership(annotationTag ?? []), request.SourceCodePage ?? 0);
        }
        int width = file.GetField(TiffTag.IMAGEWIDTH)[0].ToInt(), height = file.GetField(TiffTag.IMAGELENGTH)[0].ToInt();
        if (width is < 1 or > 200000 || height is < 1 or > 200000) throw PageReadFailure.Invalid("TiffMetadata", "DimensionsOutsideLimit", 200000, Math.Max(width, height));
        int orientation = file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt();
        if (orientation is < 1 or > 8) throw new NotSupportedException("Unsupported TIFF orientation.");
        if (annotations is not null && orientation != 1) throw new UnsupportedDocumentFeaturesException()
            { Diagnostic = new("TiffAnnotations", "AnnotatedOrientationUnsupported", Orientation: orientation) };
        var compatibility = TiffPreviewCompatibility.Inspect(file, tagSource, width, height);
        // Some legacy exporters label a single-channel JPEG as RGB. The channel count is
        // unambiguously grayscale; normalize only this ephemeral decoder directory. The JPEG
        // codec still validates its actual components/length, and source/output tags stay intact.
        if (file.GetFieldDefaulted(TiffTag.COMPRESSION)[0].ToInt() == 7 &&
            file.GetFieldDefaulted(TiffTag.SAMPLESPERPIXEL)[0].ToInt() == 1 &&
            file.GetFieldDefaulted(TiffTag.BITSPERSAMPLE)[0].ToInt() == 8 &&
            file.GetField(TiffTag.PHOTOMETRIC)?[0].ToInt() == 2 &&
            file.GetFieldDefaulted(TiffTag.PLANARCONFIG)[0].ToInt() == 1)
            file.SetField(TiffTag.PHOTOMETRIC, Photometric.MINISBLACK);
        // Explicit colour conversions sample the same unsigned values as the writer before interpolation.
        // Borrowed codec stays owned by this outer request; per-page sample cache dies before that handle.
        using var monochrome = NativePixelColorConversion.IsMonochrome(request.Color) ? TiffNativeSamples.BorrowForMonochrome(file) : null;
        // Normalize only the decoder's in-memory tag; the source is opened read-only and is never rewritten.
        file.SetField(TiffTag.ORIENTATION, Orientation.TOPLEFT);
        bool transposed = orientation >= 5;
        int orientedWidth = transposed ? height : width, orientedHeight = transposed ? width : height;
        var region = request.Region ?? new(0, 0, orientedWidth, orientedHeight);
        region.ValidateWithin(orientedWidth, orientedHeight, integralPixels: true);
        (double firstX, double firstY) = ToRaw(region.X, region.Y, width, height, orientation);
        (double lastX, double lastY) = ToRaw(region.X + region.Width, region.Y + region.Height, width, height, orientation);
        int sourceX = (int)Math.Min(firstX, lastX), sourceY = (int)Math.Min(firstY, lastY);
        int sourceWidth = (int)Math.Abs(firstX - lastX), sourceHeight = (int)Math.Abs(firstY - lastY);
        bool rotate = request.QuarterTurns % 2 != 0;
        var size = PageProtocol.Fit(rotate ? region.Height : region.Width, rotate ? region.Width : region.Height, request.MaxWidth, request.MaxHeight);
        bool swapped = transposed ^ rotate;
        int rawWidth = swapped ? size.Height : size.Width, rawHeight = swapped ? size.Width : size.Height;
        byte[] pixels = new byte[checked(rawWidth * rawHeight * 4)];
        using var coverage = request.Color is NativePixelColor.Preserve or NativePixelColor.Color &&
            rawWidth <= sourceWidth && rawHeight <= sourceHeight && (rawWidth < sourceWidth || rawHeight < sourceHeight)
            ? TiffNativeSamples.BorrowForCoverage(file, allowRgb: request.Purpose == PageRenderPurpose.Thumbnail) : null;
        var blocks = monochrome is null ? new Blocks(file, width, height, compatibility, rasterPixels) : null;
        int Pixel(int x, int y)
        {
            if (monochrome is null) return blocks!.Pixel(x, y);
            byte gray = monochrome.MonochromePixel(x, y, request.Color, CancellationToken.None);
            return unchecked((int)(0xff000000u | (uint)gray * 0x010101u));
        }
        TiffDiagnostics.EdgeContext(request, region, coverage is not null ? "AreaCoverageCandidate" :
            rawWidth == sourceWidth && rawHeight == sourceHeight ? "Exact" : "Bilinear", annotations is not null);
        if (TiffDiagnostics.CaptureEdges) TiffDiagnostics.BeginSourceEdges(width, height, file.ScanlineSize());
        // Decode in source row order even for a rotated view: column traversal repeatedly decompresses strips.
        bool areaRendered = false;
        if (coverage is not null)
        {
            using var areaTiming = TiffDiagnostics.Measure("AreaCoverage", inclusive: true);
            var area = new GrayAreaCoverage(sourceX, sourceY, sourceWidth, sourceHeight, rawWidth, rawHeight);
            try
            {
                coverage.VisitBlocks(sourceX, sourceY, sourceWidth, sourceHeight, (bytes, x, y, bw, bh, stride, bits, msb, invert) =>
                {
                    if (TiffDiagnostics.CaptureEdges)
                        TiffDiagnostics.ObserveSourceBlock(x, y, bw, bh, (px, py) =>
                        {
                            int offset = py * stride;
                            if (coverage.Channels == 3) return 0xff000000u | (uint)(bytes[offset + px * 3] | bytes[offset + px * 3 + 1] << 8 | bytes[offset + px * 3 + 2] << 16);
                            int gray = bits == 8 ? bytes[offset + px] : ((bytes[offset + px / 8] >> (msb ? 7 - px % 8 : px % 8)) & 1) * 255;
                            if (invert) gray = 255 - gray;
                            return 0xff000000u | (uint)gray * 0x010101u;
                        });
                    if (coverage.Channels == 3) area.AddRgbBlock(bytes, x, y, bw, bh, stride, bits, msb, invert);
                    else area.AddBlock(bytes, x, y, bw, bh, stride, bits, msb, invert);
                }, CancellationToken.None);
                area.CopyTo(pixels); areaRendered = true;
            }
            catch (InvalidDataException) when (coverage.Channels == 3)
            {
                // Short legacy RGB strips still use the existing checked recovery below. Never publish
                // a partial area accumulator; an unrecoverable block also fails in the RGBA path.
            }
        }
        if (!areaRendered && rawWidth == sourceWidth && rawHeight == sourceHeight)
        {
            // A 1:1 view needs no interpolation. Read each source sample once instead of four
            // identical taps and twelve floating-point channel combinations per output pixel.
            for (int y = 0; y < rawHeight; y++)
                for (int x = 0; x < rawWidth; x++)
                {
                    int rgba = Pixel(sourceX + x, sourceY + y), white = 255 - (int)((uint)rgba >> 24), dest = (y * rawWidth + x) * 4;
                    pixels[dest] = (byte)Math.Min(255, ((rgba >> 16) & 255) + white);
                    pixels[dest + 1] = (byte)Math.Min(255, ((rgba >> 8) & 255) + white);
                    pixels[dest + 2] = (byte)Math.Min(255, (rgba & 255) + white);
                    pixels[dest + 3] = 255;
                }
        }
        else if (!areaRendered)
        {
            // Horizontal taps are invariant across rows, and vertical taps across a row.
            // Precomputing them keeps the bilinear result unchanged while removing repeated division/clamping.
            var columns = new (int First, int Second, double Fraction)[rawWidth];
            for (int x = 0; x < rawWidth; x++)
            {
                double sx = Math.Clamp(sourceX + (x + 0.5) / rawWidth * sourceWidth - 0.5, sourceX, sourceX + sourceWidth - 1);
                int first = (int)sx; columns[x] = (first, Math.Min(first + 1, sourceX + sourceWidth - 1), sx - first);
            }
            for (int y = 0; y < rawHeight; y++)
            {
                double sy = Math.Clamp(sourceY + (y + 0.5) / rawHeight * sourceHeight - 0.5, sourceY, sourceY + sourceHeight - 1);
                int y0 = (int)sy, y1 = Math.Min(y0 + 1, sourceY + sourceHeight - 1); double fy = sy - y0;
                for (int x = 0; x < rawWidth; x++)
                {
                    var (x0, x1, fx) = columns[x];
                    int a = Pixel(x0, y0), b = Pixel(x1, y0), c = Pixel(x0, y1), d = Pixel(x1, y1);
                    int dest = (y * rawWidth + x) * 4;
                    for (int channel = 0; channel < 3; channel++)
                    {
                        int shift = (2 - channel) * 8; // LibTiff ABGR integer to BGRA bytes, composited on white.
                        static int Component(int rgba, int shift) => Math.Min(255, ((rgba >> shift) & 255) + 255 - (int)((uint)rgba >> 24));
                        double top = Component(a, shift) * (1 - fx) + Component(b, shift) * fx;
                        double bottom = Component(c, shift) * (1 - fx) + Component(d, shift) * fx;
                        pixels[dest + channel] = (byte)Math.Clamp((int)Math.Round(top * (1 - fy) + bottom * fy), 0, 255);
                    }
                    pixels[dest + 3] = 255;
                }
            }
        }
        TiffDiagnostics.EdgeResampling(areaRendered ? coverage!.Channels == 3 ? "RgbAreaCoverage" : "GrayAreaCoverage" :
            rawWidth == sourceWidth && rawHeight == sourceHeight ? "Exact" : "Bilinear");
        TiffDiagnostics.EdgeStage(areaRendered ? "AreaCoverageBase" : "SampledBase", pixels, rawWidth, rawHeight);
        if (orientation != 1 || request.QuarterTurns != 0 || region.FlipX || region.FlipY)
        {
            if (accelerator?.TryTransform(pixels, rawWidth, rawHeight, orientation, request.QuarterTurns, region.FlipX, region.FlipY, out var accelerated) == true)
                pixels = accelerated!;
            else
            {
                byte[] transformed = new byte[pixels.Length];
                for (int y = 0; y < rawHeight; y++)
                    for (int x = 0; x < rawWidth; x++)
                    {
                        (int ox, int oy) = orientation switch
                        {
                            2 => (rawWidth - 1 - x, y),
                            3 => (rawWidth - 1 - x, rawHeight - 1 - y),
                            4 => (x, rawHeight - 1 - y),
                            5 => (y, x),
                            6 => (rawHeight - 1 - y, x),
                            7 => (rawHeight - 1 - y, rawWidth - 1 - x),
                            8 => (y, rawWidth - 1 - x),
                            _ => (x, y)
                        };
                        int ow = transposed ? rawHeight : rawWidth, oh = transposed ? rawWidth : rawHeight;
                        if (region.FlipX) ox = ow - 1 - ox;
                        if (region.FlipY) oy = oh - 1 - oy;
                        (ox, oy) = request.QuarterTurns switch { 1 => (oh - 1 - oy, ox), 2 => (ow - 1 - ox, oh - 1 - oy), 3 => (oy, ow - 1 - ox), _ => (ox, oy) };
                        Buffer.BlockCopy(pixels, (y * rawWidth + x) * 4, transformed, (oy * size.Width + ox) * 4, 4);
                    }
                pixels = transformed;
            }
        }
        var frame = new PageFrame(count, size.Width, size.Height, pixels, 0);
        TiffDiagnostics.EdgeStage("TransformedBase", pixels, frame.Width, frame.Height);
        if (annotations is not null)
        {
            using var annotationTiming = TiffDiagnostics.Measure("AnnotationComposition", inclusive: true);
            var visible = new NativeAnnotationBounds(region.X, region.Y, region.Width, region.Height);
            double? Dpi(TiffTag tag)
            {
                int unit = file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt();
                double? value = file.GetField(tag)?[0].ToDouble();
                return unit switch { 2 => value, 3 => value * 2.54, _ => null };
            }
            var viewport = new AnnotationRasterViewport(AnnotationPageGeometry.Map(region, request.QuarterTurns, frame.Width, frame.Height), visible,
                Dpi(TiffTag.XRESOLUTION), Dpi(TiffTag.YRESOLUTION));
            annotationRasterizer!.Draw(frame, viewport, WangAnnotationRasterSource.Layers(annotations, visible, preview, width, height, CancellationToken.None), CancellationToken.None);
        }
        TiffDiagnostics.EdgeStage("SeparateAnnotations", pixels, frame.Width, frame.Height);
        return frame with { HasMissingRasterBlocks = monochrome?.HasMissingRasterBlocks == true || coverage?.HasMissingRasterBlocks == true || blocks?.HasMissingRasterBlocks == true,
            StampView = StampPageViewFactory.Tiff(file, orientation, width, height, request, frame),
            SourceGeometry = new(orientedWidth, orientedHeight, "Pixels", request.PageIndex, request.QuarterTurns) };
    }

    /// <summary>Inverse original TIFF orientation for edge coordinates; ROI sampling remains in source strip order.</summary>
    private static (double X, double Y) ToRaw(double x, double y, int width, int height, int orientation) => orientation switch
    {
        2 => (width - x, y),
        3 => (width - x, height - y),
        4 => (x, height - y),
        5 => (y, x),
        6 => (y, height - x),
        7 => (width - y, height - x),
        8 => (width - y, x),
        _ => (x, y)
    };

    /// <summary>At most 1024 decoded blocks/128 MiB, with recycled evictions; enough to retain a row of tiles.</summary>
    private sealed class Blocks
    {
        private readonly Tiff file;
        private readonly int width, height, blockWidth, blockHeight;
        private readonly bool tiled;
        private readonly TiffPreviewCompatibility? compatibility;
        private readonly INativeRasterPixelDecoder? rasterPixels;
        private readonly Dictionary<(int X, int Y), (int[] Pixels, long Access)> cache = [];
        private long clock, bytes;
        private int lastX = -1, lastY = -1;
        private int[]? lastPixels;
        internal bool HasMissingRasterBlocks { get; private set; }
        internal Blocks(Tiff file, int width, int height, TiffPreviewCompatibility? compatibility, INativeRasterPixelDecoder? rasterPixels)
        {
            this.compatibility = compatibility;
            this.rasterPixels = rasterPixels;
            this.file = file; this.width = width; this.height = height; tiled = file.IsTiled();
            blockWidth = tiled ? file.GetField(TiffTag.TILEWIDTH)[0].ToInt() : width;
            blockHeight = tiled ? file.GetField(TiffTag.TILELENGTH)[0].ToInt() : Math.Min(height, file.GetFieldDefaulted(TiffTag.ROWSPERSTRIP)[0].ToInt());
            if (blockHeight == -1) blockHeight = height;
            if (blockWidth <= 0 || blockHeight <= 0 || (long)blockWidth * blockHeight * 4 > 64 * 1024 * 1024)
                throw new NotSupportedException("TIFF block exceeds the decoder budget.");
        }
        internal int Pixel(int x, int y)
        {
            var key = (X: x / blockWidth, Y: y / blockHeight);
            // Adjacent resampling taps normally share a block. Avoid millions of dictionary writes
            // per displayed page; LRU age only needs updating when the active block changes.
            int actualHeight = tiled ? blockHeight : Math.Min(blockHeight, height - key.Y * blockHeight);
            int index = (actualHeight - 1 - y % blockHeight) * blockWidth + x % blockWidth;
            if (lastX == key.X && lastY == key.Y) return lastPixels![index];
            if (!cache.TryGetValue(key, out var block))
            {
                long required = (long)blockWidth * blockHeight * 4;
                int[]? recycled = null;
                while (cache.Count >= (tiled ? 1024 : 4) || bytes + required > 128 * 1024 * 1024)
                {
                    var oldest = cache.MinBy(e => e.Value.Access); bytes -= oldest.Value.Pixels.LongLength * 4; cache.Remove(oldest.Key);
                    if (oldest.Value.Pixels.LongLength * 4 == required) recycled = oldest.Value.Pixels;
                }
                int[] data = recycled ?? new int[blockWidth * blockHeight];
                int indexOfBlock = tiled ? checked(key.Y * ((width + blockWidth - 1) / blockWidth) + key.X) : key.Y;
                bool missing = file.IsMissingRasterBlock(indexOfBlock);
                bool ok;
                if (missing) { Array.Fill(data, -1); HasMissingRasterBlocks = true; ok = true; }
                else if (!tiled && compatibility?.DecodeJpegStrip(key.Y, data, actualHeight, rasterPixels) == true) ok = true;
                else ok = tiled ? file.ReadRGBATile(key.X * blockWidth, key.Y * blockHeight, data) : file.ReadRGBAStrip(key.Y * blockHeight, data);
                if (!ok && !tiled && compatibility?.RecoverShortRgbStrip(key.Y, data, actualHeight) == true)
                { ok = true; HasMissingRasterBlocks = true; }
                if (!ok) throw PageReadFailure.Invalid("TiffRaster", "BlockDecodeRejected");
                if (TiffDiagnostics.CaptureEdges)
                    TiffDiagnostics.ObserveSourceBlock(key.X * blockWidth, key.Y * blockHeight,
                        Math.Min(blockWidth, width - key.X * blockWidth), Math.Min(blockHeight, height - key.Y * blockHeight),
                        (px, py) => unchecked((uint)data[(actualHeight - 1 - py) * blockWidth + px]));
                block = (data, 0); bytes += required;
            }
            cache[key] = (block.Pixels, ++clock);
            lastX = key.X; lastY = key.Y; lastPixels = block.Pixels;
            return block.Pixels[index];
        }
    }
}
