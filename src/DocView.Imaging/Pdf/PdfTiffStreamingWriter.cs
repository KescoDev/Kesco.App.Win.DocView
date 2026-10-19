using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Последовательный вывод TIFF/PDF без потерь с ограниченными серыми и RGB-полосами, без системного графа изображений всего документа.</summary>
/// <remarks>Only layer-free TIFF intents enter this path. Retained Wang layers return to the existing authoring
/// path before output creation. Descriptive ASCII tags are retained verbatim in per-page named streams.
/// Colour/profile/sample admission and source seals remain mandatory. The provider owns partial cleanup.</remarks>
internal static class PdfTiffStreamingWriter
{
    private const int BandPixels = 1024 * 1024, MaximumObjects = 1_000_000;
    private static readonly HashSet<ushort> DescriptionTags = [269, 270, 271, 272, 285, 305, 306, 315, 316];
    private sealed record Band(int Width, int Height, int Channels, string Hash, float A, float D, float E, float F);
    private sealed record PageProof(Band[] Bands, NativeEditingPage Geometry);

    internal static bool IsCandidate(NativeOutputPlan plan) => plan is not null && !plan.Pages.IsDefaultOrEmpty &&
        plan.Pages.All(p => p is not null && p.Page?.Tiff is not null && p.Edits.IsDefaultOrEmpty &&
            !p.HasModifiedLayers && p.RemovedOrdinals.IsDefaultOrEmpty);

    internal static PreparedNativeOutput? TryPrepare(NativeOutputPlan plan, CancellationToken token)
    {
        var sources = new ClassicTiffOutputSource?[plan.Sources.Length];
        byte[] buffer = new byte[128 * 1024];
        try
        {
            ClassicTiffOutputSource Source(int index) => sources[index] ??= ClassicTiffOutputSource.Open(plan.Sources[index], buffer, token);
            // Допуск предшествует созданию файла; после начала записи запасного пути нет.
            foreach (var intent in plan.Pages)
            {
                var source = Source(intent.Source); var directory = source.ReadDirectory(intent.Page.SourcePageIndex, token);
                if (directory.Tags.Any(t => !PdfTiffSource.PixelTags.Contains(t.Number) &&
                    !(DescriptionTags.Contains(t.Number) && t.Type == 2)))
                    throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffMetadata);
                if (intent.Annotations != NativeAnnotationOutput.Remove && directory.Tags.Any(t => t.Number == 32932 && t.Bytes > 0))
                    return null;
                using var samples = Samples(source, directory, intent);
            }
            var proofs = new List<PageProof>(plan.Pages.Length);
            using (var file = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length))
            using (var writer = new Writer(file, plan.MaximumBytes, token))
            {
                int catalog = writer.Reserve(), pages = writer.Reserve(); var children = new List<int>(plan.Pages.Length);
                writer.Text("%PDF-1.7\n%DocView streaming TIFF\n");
                foreach (var intent in plan.Pages)
                {
                    token.ThrowIfCancellationRequested();
                    var source = Source(intent.Source); var directory = source.ReadDirectory(intent.Page.SourcePageIndex, token);
                    using var samples = Samples(source, directory, intent);
                    int width = checked((int)intent.Crop.Width), height = checked((int)intent.Crop.Height);
                    int channels = NativePixelColorConversion.IsMonochrome(intent.Color) ||
                        samples.Channels == 1 && samples.Layout.Photometric is 0 or 1 ? 1 : 3;
                    int bandRows = Math.Max(1, BandPixels / width);
                    var bands = new List<Band>(); var images = new List<int>(); var content = new StringBuilder();
                    double pw = width * 72 / intent.Page.DpiX!.Value, ph = height * 72 / intent.Page.DpiY!.Value;
                    int pageId = writer.Reserve(); children.Add(pageId);
                    byte[] row = new byte[checked(width * channels)];
                    try
                    {
                        for (int y = 0; y < height; y += bandRows)
                        {
                            token.ThrowIfCancellationRequested(); int rows = Math.Min(bandRows, height - y);
                            int image = writer.Reserve(); images.Add(image);
                            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                            int startY = y;
                            // Один сжатый поток записывается напрямую; в памяти остаются только строка и кэш блоков TIFF.
                            writer.Compressed(image, $"/Type /XObject /Subtype /Image /Width {width} /Height {rows} /ColorSpace /{(channels == 1 ? "DeviceGray" : "DeviceRGB")} /BitsPerComponent 8 /Interpolate false /DecodeParms << /Predictor 2 /Colors {channels} /BitsPerComponent 8 /Columns {width} >>", compressed =>
                            {
                                Span<byte> rgba = stackalloc byte[4];
                                for (int dy = 0; dy < rows; dy++)
                                {
                                    token.ThrowIfCancellationRequested();
                                    int sy = checked((int)intent.Crop.Y + startY + dy);
                                    for (int x = 0; x < width; x++)
                                    {
                                        if ((x & 4095) == 0) token.ThrowIfCancellationRequested();
                                        var raw = NativePixelGeometry.ToRawTiffSource(intent.Page.Tiff!, checked((int)intent.Crop.X + x), sy);
                                        samples.BurnPixel(raw.X, raw.Y, rgba, intent.Color, token);
                                        row[x * channels] = rgba[2];
                                        if (channels == 3) { row[x * 3 + 1] = rgba[1]; row[x * 3 + 2] = rgba[0]; }
                                    }
                                    hash.AppendData(row);
                                    // Горизонтальный предиктор TIFF работает без потерь; предотвращает разрастание градиентов источника в простом потоке RGB Flate.
                                    for (int b = row.Length - 1; b >= channels; b--) row[b] = unchecked((byte)(row[b] - row[b - channels]));
                                    compressed.Write(row);
                                }
                            });
                            double top = (double)y / height * ph, bottom = (double)(y + rows) / height * ph;
                            double sx = intent.Crop.FlipX ? -pw : pw, tx = intent.Crop.FlipX ? pw : 0;
                            double syScale = intent.Crop.FlipY ? top - bottom : bottom - top;
                            double ty = intent.Crop.FlipY ? bottom : ph - bottom;
                            bands.Add(new(width, rows, channels, Convert.ToHexString(hash.GetHashAndReset()), (float)sx, (float)syScale, (float)tx, (float)ty));
                            content.Append(FormattableString.Invariant($"q {N(sx)} 0 0 {N(syScale)} {N(tx)} {N(ty)} cm /I{images.Count - 1} Do Q\n"));
                        }
                    }
                    finally { Array.Clear(row); }
                    var metadata = new StringBuilder();
                    foreach (var tag in directory.Tags.Where(t => DescriptionTags.Contains(t.Number)))
                    {
                        int id = writer.Reserve(); metadata.Append($"/T{tag.Number} {id} 0 R ");
                        writer.Compressed(id, $"/DocViewTiffTag {tag.Number} /DocViewTiffType {tag.Type} /DocViewTiffCount {tag.Count}", compressed =>
                        {
                            long remaining = tag.Bytes, position = tag.Position;
                            while (remaining > 0)
                            {
                                token.ThrowIfCancellationRequested(); int count = (int)Math.Min(buffer.Length, remaining);
                                ClassicTiffOutputSource.ReadAt(source.Guard, position, buffer.AsSpan(0, count));
                                compressed.Write(buffer, 0, count); position += count; remaining -= count;
                            }
                        });
                    }
                    int contents = writer.Reserve(); writer.Compressed(contents, "", output => output.Write(Encoding.ASCII.GetBytes(content.ToString())));
                    string resources = string.Join(" ", images.Select((id, index) => $"/I{index} {id} 0 R"));
                    writer.Object(pageId, FormattableString.Invariant($"<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 {N(pw)} {N(ph)}] /CropBox [0 0 {N(pw)} {N(ph)}] /Rotate {intent.QuarterTurns * 90} /Resources << /XObject << {resources} >> >> /Contents {contents} 0 R /DocViewSourceTags << {metadata} >> >>"));
                    var box = new NativePdfBox(0, 0, (float)pw, (float)ph);
                    proofs.Add(new(bands.ToArray(), new(proofs.Count, intent.QuarterTurns % 2 == 0 ? (float)pw : (float)ph,
                        intent.QuarterTurns % 2 == 0 ? (float)ph : (float)pw, 72, 72, Pdf: new(intent.QuarterTurns, box, box, box))));
                }
                writer.Object(pages, $"<< /Type /Pages /Count {children.Count} /Kids [{string.Join(" ", children.Select(id => $"{id} 0 R"))}] >>");
                writer.Object(catalog, $"<< /Type /Catalog /Pages {pages} 0 R >>"); writer.Finish(catalog); file.Flush(true);
            }
            return Reopen(plan, proofs, token);
        }
        finally { foreach (var source in sources) source?.Dispose(); Array.Clear(buffer); }
    }

    private static TiffNativeSamples Samples(ClassicTiffOutputSource source, ClassicTiffOutputSource.Directory directory, NativeOutputPage intent)
    {
        TiffNativeSamples? samples = null;
        try
        {
            samples = new(source, intent.Page, directory); samples.ValidateBurn(intent.Color);
            samples.ValidatePdfRowWorkingBand(intent.Page, intent.Crop); return samples;
        }
        catch (UnsupportedDocumentFeaturesException) { samples?.Dispose(); throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.TiffSamples); }
        catch { samples?.Dispose(); throw; }
    }

    private static PreparedNativeOutput Reopen(NativeOutputPlan plan, List<PageProof> proofs, CancellationToken token)
    {
        using var guard = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        fpdfview.FPDF_InitLibrary();
        var metadata = ImmutableArray.CreateBuilder<NativeEditingPage>(proofs.Count);
        try
        {
            // Закрытие и повторное открытие для каждой страницы ограничивает удержание разобранных изображений и декодированных потоков PDFium в длинном документе.
            for (int index = 0; index < proofs.Count; index++)
            {
                token.ThrowIfCancellationRequested(); var proof = proofs[index];
                var document = fpdfview.FPDF_LoadDocument(plan.OutputPath, null) ?? throw new IOException("Streaming PDF reopen failed.");
                try
                {
                    if (fpdfview.FPDF_GetPageCount(document) != proofs.Count) throw new IOException("Streaming PDF page count differs.");
                    var page = fpdfview.FPDF_LoadPage(document, index) ?? throw new IOException("Streaming PDF page missing.");
                    try
                    {
                        var geometry = PdfNativeGeometry.Read(page);
                        if (geometry != proof.Geometry.Pdf || !PdfSourceGeometry.NearlyEqual(fpdfview.FPDF_GetPageWidthF(page), proof.Geometry.Width) ||
                            !PdfSourceGeometry.NearlyEqual(fpdfview.FPDF_GetPageHeightF(page), proof.Geometry.Height) ||
                            fpdf_annot.FPDFPageGetAnnotCount(page) != 0 || fpdf_edit.FPDFPageCountObjects(page) != proof.Bands.Length)
                            throw new IOException("Streaming PDF geometry/layers differ.");
                        for (int band = 0; band < proof.Bands.Length; band++) VerifyBand(page, band, proof.Bands[band], token);
                        metadata.Add(proof.Geometry);
                    }
                    finally { fpdfview.FPDF_ClosePage(page); }
                }
                finally { fpdfview.FPDF_CloseDocument(document); }
            }
        }
        finally { fpdfview.FPDF_DestroyLibrary(); }
        token.ThrowIfCancellationRequested();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); byte[] buffer = new byte[128 * 1024];
        int read; while ((read = guard.Read(buffer)) > 0) { token.ThrowIfCancellationRequested(); hash.AppendData(buffer.AsSpan(0, read)); }
        return new(guard.Length, Convert.ToHexString(hash.GetHashAndReset()), proofs.Count, false, metadata.MoveToImmutable());
    }

    private static void VerifyBand(FpdfPageT page, int index, Band proof, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var image = fpdf_edit.FPDFPageGetObject(page, index);
        uint width = 0, height = 0;
        if (image is null || fpdf_edit.FPDFPageObjGetType(image) != 3 ||
            fpdf_edit.FPDFImageObjGetImagePixelSize(image, ref width, ref height) == 0 || width != proof.Width || height != proof.Height)
            throw new IOException("Streaming PDF band dimensions differ.");
        using var matrix = new FS_MATRIX_();
        if (fpdf_edit.FPDFPageObjGetMatrix(image, matrix) == 0 || matrix.A != proof.A || matrix.B != 0 || matrix.C != 0 ||
            matrix.D != proof.D || matrix.E != proof.E || matrix.F != proof.F)
            throw new IOException("Streaming PDF band placement differs.");
        ulong expected = checked((ulong)proof.Width * (ulong)proof.Height * (ulong)proof.Channels);
        if (expected > BandPixels * 3 || fpdf_edit.FPDFImageObjGetImageDataDecoded(image, IntPtr.Zero, 0) != expected)
            throw new IOException("Streaming PDF band length differs.");
        byte[] bytes = new byte[checked((int)expected)]; var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try
        {
            if (fpdf_edit.FPDFImageObjGetImageDataDecoded(image, pin.AddrOfPinnedObject(), expected) != expected ||
                Convert.ToHexString(SHA256.HashData(bytes)) != proof.Hash) throw new IOException("Streaming PDF band samples differ.");
        }
        finally { pin.Free(); Array.Clear(bytes); }
    }

    private static string N(double value) => value.ToString("0.#########", CultureInfo.InvariantCulture);

    /// <summary>Небольшое средство записи косвенных объектов и xref. Все байты потоков идут в ограниченный закрытый файл; содержимое PDF и источника не журналируется.</summary>
    private sealed class Writer(Stream destination, long maximum, CancellationToken token) : Stream
    {
        private readonly List<long> offsets = [0];
        internal int Reserve() { if (offsets.Count >= MaximumObjects) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.OutputCapacity); offsets.Add(-1); return offsets.Count - 1; }
        internal void Text(string value) => Write(Encoding.ASCII.GetBytes(value));
        private void Begin(int id) { if (offsets[id] != -1) throw new InvalidOperationException("Duplicate PDF object."); offsets[id] = destination.Position; Text($"{id} 0 obj\n"); }
        internal void Object(int id, string value) { Begin(id); Text(value); Text("\nendobj\n"); }
        internal void Compressed(int id, string dictionary, Action<Stream> fill)
        {
            int length = Reserve(); Begin(id); Text($"<< {dictionary} /Filter /FlateDecode /Length {length} 0 R >>\nstream\n");
            long start = destination.Position;
            using (var compressed = new ZLibStream(this, CompressionLevel.Optimal, leaveOpen: true)) fill(compressed);
            long bytes = destination.Position - start; Text("\nendstream\nendobj\n"); Object(length, bytes.ToString(CultureInfo.InvariantCulture));
        }
        internal void Finish(int root)
        {
            if (offsets.Skip(1).Any(value => value < 0)) throw new IOException("Unwritten PDF object.");
            long start = destination.Position; Text($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
            foreach (long offset in offsets.Skip(1)) Text(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text($"trailer\n<< /Size {offsets.Count} /Root {root} 0 R >>\nstartxref\n{start.ToString(CultureInfo.InvariantCulture)}\n%%EOF\n");
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            token.ThrowIfCancellationRequested();
            if (buffer.Length > maximum - destination.Position) throw new UnsupportedDocumentFeaturesException(NativeOutputRefusal.OutputCapacity);
            destination.Write(buffer);
        }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => destination.Length;
        public override long Position { get => destination.Position; set => throw new NotSupportedException(); }
        public override void Flush() => destination.Flush();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
