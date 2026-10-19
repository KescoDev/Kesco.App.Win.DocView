using System.Buffers.Binary;
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Допуск и встраивание закодированного JPEG без потерь для средства записи PDF, а не преобразование просмотра в оригинал.</summary>
/// <remarks>Requires the writer's initialized PDFium lifetime and sealed input guard. One admitted JPEG becomes
/// a temporary single-page PDF with physical dimensions from actual XY DPI. Caller owns returned document;
/// this helper owns page/image/callback handles until transfer. Unsupported ICC/Adobe/multiframe/color/crop
/// capabilities fail rather than stripping profiles or retaining cropped-out pixels. No decoder raster is allocated.</remarks>
internal static class PdfJpegSource
{
    internal const long MaximumEncodedBytes = NativeRasterDecodeLimits.MaximumJpegBytes;
    internal const long MaximumIncludedBytes = 64 * 1024 * 1024;

    /// <summary>Проверяет неизменное намерение страницы до создания выходного файла; метаданные источника перепроверяются при открытии.</summary>
    internal static void Validate(NativeOutputPage intent, NativeOutputSource source)
    {
        var page = intent.Page; var raw = page.Raster ?? throw new ArgumentException("Missing JPEG source facts."); raw.Validate(page);
        if (NativeSourceFormat.FromPath(source.FilePath) != "JPG" || source.ExpectedPages != 1 || source.ExpectedBytes > MaximumEncodedBytes ||
            page.DpiX is null || page.DpiY is null || intent.Crop.X != 0 || intent.Crop.Y != 0 || intent.Crop.Width != page.Width || intent.Crop.Height != page.Height ||
            !intent.RemovedOrdinals.IsDefaultOrEmpty ||
            intent.Color is not (NativePixelColor.Preserve or NativePixelColor.Color)) throw new UnsupportedDocumentFeaturesException();
        if (!intent.Edits.IsDefaultOrEmpty && (page.DpiX != page.DpiY || intent.Annotations is not (NativeAnnotationOutput.Keep or NativeAnnotationOutput.Burn) ||
            intent.Annotations == NativeAnnotationOutput.Keep && (intent.Crop.FlipX || intent.Crop.FlipY) || intent.Edits.Any(edit => edit.SourceOrdinal is not null)))
            throw new UnsupportedDocumentFeaturesException();
        _ = PdfRasterPageConversion.PhysicalSize(page);
    }


    /// <summary>Перепроверяет сведения формата и допуск цвета, копирует сжатые байты в PDFium и передаёт документ с фактической исходной геометрией страницы.</summary>
    internal static unsafe (FpdfDocumentT Document, NativeEditingPage Page) Create(FileStream guard, string path,
        NativeEditingPage expected, IRasterPageDecoder decoder, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); var raw = expected.Raster ?? throw new ArgumentException("Missing JPEG geometry."); raw.Validate(expected);
        var actual = decoder.Inspect(path, "JPG"); var density = RasterDensityReader.Read(guard, "JPG");
        if (raw != new NativeRasterPage(actual.Width, actual.Height, actual.Orientation, density.X, density.Y)) throw new FileMetadataMismatchException();
        NativeJpegColorAdmission.Validate(guard, raw, token); var size = PdfRasterPageConversion.PhysicalSize(expected);
        var document = fpdf_edit.FPDF_CreateNewDocument() ?? throw new IOException("JPEG PDF allocation failed.");
        try
        {
            var page = fpdf_edit.FPDFPageNew(document, 0, size.Width, size.Height) ?? throw new IOException("JPEG PDF page allocation failed.");
            NativeEditingPage metadata;
            try
            {
                var image = fpdf_edit.FPDFPageObjNewImageObj(document) ?? throw new IOException("JPEG PDF image allocation failed."); bool inserted = false;
                try
                {
                    var reader = new Reader(guard, token);
                    using var access = new FPDF_FILEACCESS { MFileLen = (ulong)guard.Length };
                    var callback = access.MGetBlock = reader.Read;
                    int loaded;
                    try { loaded = fpdf_edit.FPDFImageObjLoadJpegFileInline(null!, 0, image, access); }
                    finally { GC.KeepAlive(callback); }
                    reader.ThrowIfFailed(); token.ThrowIfCancellationRequested();
                    if (loaded == 0) throw new UnsupportedDocumentFeaturesException();
                    var matrix = Matrix(expected, size.Height);
                    if (fpdf_edit.FPDFImageObjSetMatrix(image, matrix.XX, matrix.XY, matrix.YX, matrix.YY, matrix.X, matrix.Y) == 0)
                        throw new IOException("JPEG PDF matrix failed.");
                    fpdf_edit.FPDFPageInsertObject(page, image); inserted = true;
                    if (fpdf_edit.FPDFPageGenerateContent(page) == 0) throw new IOException("JPEG PDF content generation failed.");
                    metadata = new(0, fpdfview.FPDF_GetPageWidthF(page), fpdfview.FPDF_GetPageHeightF(page), 72, 72, Pdf: PdfNativeGeometry.Read(page));
                }
                finally { if (!inserted) fpdf_edit.FPDFPageObjDestroy(image); }
            }
            finally { fpdfview.FPDF_ClosePage(page); }
            token.ThrowIfCancellationRequested(); return (document, metadata);
        }
        catch { fpdfview.FPDF_CloseDocument(document); throw; }
    }

    /// <summary>Переводит координаты единичного квадрата изображения PDF в физические пункты объявленной ориентации; исходные отсчёты JPEG неизменны.</summary>
    private static AnnotationRasterTransform Matrix(NativeEditingPage page, double height)
    {
        var raw = page.Raster!;
        (double X, double Y) Map(double u, double v)
        {
            double x = u * raw.RawWidth, y = (1 - v) * raw.RawHeight;
            (x, y) = raw.Orientation switch
            {
                2 => (raw.RawWidth - x, y),
                3 => (raw.RawWidth - x, raw.RawHeight - y),
                4 => (x, raw.RawHeight - y),
                5 => (y, x),
                6 => (raw.RawHeight - y, x),
                7 => (raw.RawHeight - y, raw.RawWidth - x),
                8 => (y, raw.RawWidth - x),
                _ => (x, y)
            };
            return (x * 72 / page.DpiX!.Value, height - y * 72 / page.DpiY!.Value);
        }
        var origin = Map(0, 0); var xAxis = Map(1, 0); var yAxis = Map(0, 1);
        var matrix = new AnnotationRasterTransform(xAxis.X - origin.X, xAxis.Y - origin.Y, yAxis.X - origin.X, yAxis.Y - origin.Y, origin.X, origin.Y);
        matrix.Validate(); return matrix;
    }

    /// <summary>Проверяет закодированные байты закрытого результата вместо принятия зрительно похожего повторно сжатого растра, включая включение заметок в содержимое средствами формата.</summary>
    internal static void Verify(FpdfPageT page, NativeOutputSource source, NativeRasterPage expected, CancellationToken token,
        bool allowFlattenedAppearance = false)
    {
        token.ThrowIfCancellationRequested();
        int index = PdfRasterImageVerification.BaseImageIndex(page, allowFlattenedAppearance);
        var image = fpdf_edit.FPDFPageGetObject(page, index) ?? throw new IOException("Prepared JPEG PDF image missing.");
        uint width = 0, height = 0;
        if (fpdf_edit.FPDFImageObjGetImagePixelSize(image, ref width, ref height) == 0 || width != expected.RawWidth || height != expected.RawHeight)
            throw new IOException("Prepared JPEG PDF pixel dimensions differ.");
        ulong count = fpdf_edit.FPDFImageObjGetImageDataRaw(image, IntPtr.Zero, 0);
        if (count != (ulong)source.ExpectedBytes || count > MaximumEncodedBytes) throw new IOException("Prepared JPEG encoded length differs.");
        byte[] data = new byte[checked((int)count)]; var pin = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            if (fpdf_edit.FPDFImageObjGetImageDataRaw(image, pin.AddrOfPinnedObject(), count) != count ||
                !StringComparer.OrdinalIgnoreCase.Equals(Convert.ToHexString(SHA256.HashData(data)), source.Sha256))
                throw new IOException("Prepared JPEG encoded identity differs.");
        }
        finally { pin.Free(); }
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Читатель заимствованного защищённого потока; сдерживает управляемые ошибки на границе C ABI и не удерживает указатели системных буферов.</summary>
    private sealed class Reader(FileStream source, CancellationToken token)
    {
        private ExceptionDispatchInfo? failure;
        /// <summary>Читает только проверенную заимствованную область системной памяти и возвращает отказ PDFium вместо исключения через ABI.</summary>
        internal unsafe int Read(IntPtr parameter, ulong position, byte* buffer, ulong count)
        {
            if (failure is not null) return 0;
            try
            {
                token.ThrowIfCancellationRequested();
                if (position > (ulong)source.Length || count > (ulong)source.Length - position || count > int.MaxValue || count != 0 && buffer == null)
                    throw new IOException("Invalid JPEG read range.");
                source.Position = (long)position; var remaining = new Span<byte>((void*)buffer, (int)count);
                while (!remaining.IsEmpty)
                { token.ThrowIfCancellationRequested(); int chunk = Math.Min(128 * 1024, remaining.Length); source.ReadExactly(remaining[..chunk]); remaining = remaining[chunk..]; }
                return 1;
            }
            catch (Exception error) { failure = ExceptionDispatchInfo.Capture(error); return 0; }
        }
        /// <summary>Повторно выдаёт исходную управляемую ошибку только после освобождения обратного вызова неуправляемым кодом.</summary>
        internal void ThrowIfFailed() => failure?.Throw();
    }
}
