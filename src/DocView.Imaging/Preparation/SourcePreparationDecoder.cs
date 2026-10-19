using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;
using PDFiumCore;

namespace DocView.Imaging;

/// <summary>Неизменное копирование источника и проверка метаданных формата только рабочего процесса; содержимое документа не переписывается.</summary>
/// <remarks>Single-threaded, synchronous technical engine isolated by the parent's finite process deadline/job.
/// Owns every file/PDF/TIFF/hash handle. Copy uses one 128 KiB buffer; inspection opens one native page at a time
/// and publishes metadata batches, never thumbnails/whole page rasters. Partial replies do not transfer ownership.
/// PDF dimensions include native rotation; original boxes/rotation survive separately for a future writer.
/// This is not a full annotation parser or text/resource-preserving save capability.</remarks>
public sealed class SourcePreparationDecoder : IDisposable
{
    private bool pdfInitialized, disposed;
    private readonly IRasterPageDecoder? rasterDecoder;

    /// <summary>Создаёт ограниченный механизм; PDFium инициализируется отложенно только для источника PDF.</summary>
    public SourcePreparationDecoder(IRasterPageDecoder? rasterDecoder = null) { this.rasterDecoder = rasterDecoder; }

    /// <summary>Исключительно создаёт закрытую копию, проверяет заголовки формата и выдаёт ровно одну окончательную квитанцию Ready.</summary>
    /// <param name="request">Trusted private adapter paths and optional authorized file metadata.</param>
    /// <param name="publish">Worker-owned synchronous framing writer; throws when the owning parent pipe closes.</param>
    /// <remarks>Parent cancellation kills this process. On a regular error this method deletes only its own newly
    /// created partial file; the adapter also owns crash cleanup. The source stays read-only and share-read locked
    /// throughout copy/inspection. A successful output must subsequently be guarded by its adapter lease.</remarks>
    public void Prepare(SourcePreparationRequest request, Action<SourcePreparationReply> publish)
    {
        ObjectDisposedException.ThrowIf(disposed, this); SourcePreparationProtocol.Validate(request);
        using var original = File.Open(request.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        PrepareCore(request, original, publish, checkSourceExtension: true);
    }

    /// <summary>Копирует дубликат рабочего процесса без повторного открытия оригинала по имени файла.</summary>
    /// <remarks>The host owns the stream. Only the registered private output is created/deleted here;
    /// native inspection, bounded copying and receipts are identical to path-based preparation.</remarks>
    public void PrepareHeld(HeldSourcePreparationRequest request, FileStream original, Action<SourcePreparationReply> publish)
    {
        ObjectDisposedException.ThrowIf(disposed, this); request.Validate();
        if (!original.CanRead || !original.CanSeek || original.CanWrite) throw new ArgumentException("Read-only held source required.");
        // Общая основа не использует SourcePath; исходного пути в этом протоколе нет.
        var metadata = new SourcePreparationRequest(string.Empty, request.PreparedPath, request.Bytes, request.Format);
        original.Position = 0;
        PrepareCore(metadata, original, publish, checkSourceExtension: false);
    }

    private void PrepareCore(SourcePreparationRequest request, FileStream original, Action<SourcePreparationReply> publish, bool checkSourceExtension)
    {
        ArgumentNullException.ThrowIfNull(publish); bool created = false;
        try
        {
            long bytes = original.Length;
            if (bytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes || request.ExpectedBytes is { } expected && expected != bytes)
                throw new FileMetadataMismatchException();
            string format = InspectFormat(original);
            if (request.ExpectedFormat is { } declared && declared != format || !HasExtension(request.PreparedPath, format) ||
                checkSourceExtension && !HasExtension(request.SourcePath, format)) throw new FileMetadataMismatchException();
            original.Position = 0; string hash;
            Directory.CreateDirectory(Path.GetDirectoryName(request.PreparedPath)!);
            using (var output = new FileStream(request.PreparedPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, FileOptions.SequentialScan))
            using (var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                created = true; byte[] buffer = new byte[128 * 1024]; long copied = 0; int read;
                while ((read = original.Read(buffer)) != 0)
                {
                    copied = checked(copied + read);
                    if (copied > bytes) throw new FileMetadataMismatchException();
                    fingerprint.AppendData(buffer, 0, read); output.Write(buffer, 0, read);
                }
                if (copied != bytes) throw new FileMetadataMismatchException();
                output.Flush(flushToDisk: true); hash = Convert.ToHexString(fingerprint.GetHashAndReset());
            }
            // Собственные библиотеки заимствуют неизменяемый файл, пока одна аренда чтения исключает параллельные запись и удаление Windows.
            using var prepared = File.Open(request.PreparedPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            int count = format switch
            {
                "TIF" => InspectTiff(request, bytes, publish),
                "PDF" => InspectPdf(request, bytes, publish),
                _ => InspectRaster(request, bytes, format, prepared, publish)
            };
            publish(new("Ready", count, bytes, format, [], hash));
        }
        catch
        {
            if (created) try { File.Delete(request.PreparedPath); } catch { /* Родитель сохраняет обязанность очистки после ошибки рабочего процесса. */ }
            throw;
        }
    }

    /// <summary>Независимо повторно открывает сохранённый PDF/TIFF и проверяет метаданные всех страниц без копирования и растеризации его байтов.</summary>
    /// <remarks>Used only by the isolated canonical-file probe after private ownership validation. Caller pins the
    /// trusted path; this engine borrows it read-only, owns/disposes its read/hash/native handles and returns scalar
    /// facts. Parent process deadline supplies cancellation; calls never overlap on one decoder. No write/delete.
    /// A verified digest does not grant document rights or prove required business finalization.</remarks>
    public StoredDocumentInspection InspectStored(string path, long expectedBytes, string expectedFormat, int expectedPages, string expectedSha256)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (string.IsNullOrWhiteSpace(path) || path.Length > 2048 || !Path.IsPathFullyQualified(path) ||
            expectedBytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes || expectedFormat is not ("PDF" or "TIF") ||
            expectedPages is <= 0 or > SourcePreparationProtocol.MaximumPages || expectedSha256 is null ||
            expectedSha256.Length != 64 || expectedSha256.Any(c => !char.IsAsciiHexDigit(c))) throw new ArgumentException("Invalid stored inspection context.");
        using var input = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length != expectedBytes || !HasExtension(path, expectedFormat)) throw new FileMetadataMismatchException();
        string format = InspectFormat(input);
        if (format != expectedFormat) throw new FileMetadataMismatchException();
        input.Position = 0;
        using var fingerprint = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024]; long observed = 0; int read;
        while ((read = input.Read(buffer)) != 0)
        {
            observed = checked(observed + read); if (observed > expectedBytes) throw new FileMetadataMismatchException();
            fingerprint.AppendData(buffer, 0, read);
        }
        string hash = Convert.ToHexString(fingerprint.GetHashAndReset());
        if (observed != expectedBytes || !string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase)) throw new FileMetadataMismatchException();
        // Закрытые методы исследования заимствуют только PreparedPath; этот псевдоним никогда не входит в API копирования или CreateNew.
        var request = new SourcePreparationRequest(path, path, expectedBytes, expectedFormat, expectedPages);
        int pages = format == "PDF" ? InspectPdf(request, expectedBytes, static _ => { }) : InspectTiff(request, expectedBytes, static _ => { });
        if (pages != expectedPages) throw new FileMetadataMismatchException();
        return new(format, pages, observed, hash);
    }

    /// <summary>Читает сигнатуру источника небольшим буфером постоянного размера вместо доверия расширению имени.</summary>
    private static string InspectFormat(FileStream source)
    {
        Span<byte> header = stackalloc byte[1024]; int read = source.Read(header); header = header[..read];
        if (read >= 4 && (header[0] == (byte)'I' && header[1] == (byte)'I' && header[2] == 42 && header[3] == 0 ||
            header[0] == (byte)'M' && header[1] == (byte)'M' && header[2] == 0 && header[3] == 42)) return "TIF";
        if (header.IndexOf("%PDF-"u8) >= 0) return "PDF";
        foreach (string format in new[] { "JPG", "PNG", "BMP" }) if (NativeSourceFormat.Matches(format, header)) return format;
        throw new NotSupportedException("Unsupported native source format.");
    }
    /// <summary>Ограничивает вход декодера и рабочие копии реализованными форматами.</summary>
    private static bool HasExtension(string path, string format) => NativeSourceFormat.FromPath(path) == format;

    /// <summary>Проверяет локальный растр без декодирования пикселей; исходные плотность и ориентация отделены от нормализованных координат.</summary>
    private int InspectRaster(SourcePreparationRequest request, long bytes, string format, Stream prepared, Action<SourcePreparationReply> publish)
    {
        ValidateCount(1, request);
        var raw = rasterDecoder?.Inspect(request.PreparedPath, format) ?? throw new NotSupportedException("Raster inspection backend unavailable.");
        raw.Validate(); var dpi = RasterDensityReader.Read(prepared, format); bool transpose = raw.Orientation >= 5;
        var page = new NativeEditingPage(0, transpose ? raw.Height : raw.Width, transpose ? raw.Width : raw.Height,
            transpose ? dpi.Y : dpi.X, transpose ? dpi.X : dpi.Y, Raster: new(raw.Width, raw.Height, raw.Orientation, dpi.X, dpi.Y));
        publish(new("Pages", 1, bytes, format, [page])); return 1;
    }

    /// <summary>Однократно обходит цепочку директорий, сохраняя исходные разрешение и ориентацию без декодирования полос.</summary>
    private static int InspectTiff(SourcePreparationRequest request, long bytes, Action<SourcePreparationReply> publish)
    {
        using var file = Tiff.Open(request.PreparedPath, "r") ?? throw new InvalidDataException("TIFF cannot be opened.");
        int count = file.NumberOfDirectories(); ValidateCount(count, request);
        if (count > short.MaxValue) throw new NotSupportedException("TIFF directory count exceeds supported addressing.");
        if (!file.SetDirectory(0)) throw new InvalidDataException("TIFF first directory missing.");
        var batch = new List<NativeEditingPage>(SourcePreparationProtocol.BatchPages);
        for (int index = 0; index < count; index++)
        {
            int width = file.GetField(TiffTag.IMAGEWIDTH)?[0].ToInt() ?? 0, height = file.GetField(TiffTag.IMAGELENGTH)?[0].ToInt() ?? 0;
            int orientation = file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt();
            int unit = file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt();
            if (width is < 1 or > 200000 || height is < 1 or > 200000 || orientation is < 1 or > 8 || unit is < 1 or > 3)
                throw new InvalidDataException("Invalid native TIFF geometry.");
            double? x = Resolution(file, TiffTag.XRESOLUTION), y = Resolution(file, TiffTag.YRESOLUTION);
            double? dpiX = unit == 1 ? null : unit == 3 ? x * 2.54 : x;
            double? dpiY = unit == 1 ? null : unit == 3 ? y * 2.54 : y;
            bool transpose = orientation >= 5;
            batch.Add(new(index, transpose ? height : width, transpose ? width : height, transpose ? dpiY : dpiX,
                transpose ? dpiX : dpiY, new(width, height, orientation, x, y, unit)));
            if (batch.Count == SourcePreparationProtocol.BatchPages || index == count - 1)
            { publish(new("Pages", count, bytes, "TIF", batch.ToArray())); batch.Clear(); }
            if (index < count - 1 && !file.ReadDirectory()) throw new InvalidDataException("TIFF directory chain ended early.");
        }
        return count;
    }
    /// <summary>Отсутствующая или нулевая плотность неизвестна, но не является причиной отклонить допустимые пиксели; DPI не выдумывается.</summary>
    private static double? Resolution(Tiff file, TiffTag tag)
    {
        var values = file.GetField(tag); if (values is null) return null;
        double value = values[0].ToDouble();
        if (value == 0) return null;
        if (!double.IsFinite(value) || value <= 0) throw new InvalidDataException("Invalid TIFF resolution.");
        return value;
    }

    /// <summary>Проверяет строгие исходные области и поворот с одним сроком жизни документа на страницу.</summary>
    /// <remarks>PDFium retains parsed image resources on the document after ClosePage. Closing the document
    /// bounds cumulative native retention under the unchanged worker quota, including image-heavy sources.
    /// The caller holds the immutable prepared-file seal throughout; every reopened document must retain
    /// the exact validated page count. No width/height-only substitute or source rewrite is permitted.</remarks>
    private int InspectPdf(SourcePreparationRequest request, long bytes, Action<SourcePreparationReply> publish)
    {
        if (!pdfInitialized) { fpdfview.FPDF_InitLibrary(); pdfInitialized = true; }
        int count;
        var header = fpdfview.FPDF_LoadDocument(request.PreparedPath, null) ?? throw new InvalidDataException("PDF cannot be opened.");
        try { count = fpdfview.FPDF_GetPageCount(header); ValidateCount(count, request); }
        finally { fpdfview.FPDF_CloseDocument(header); }
        var batch = new List<NativeEditingPage>(SourcePreparationProtocol.BatchPages);
        for (int index = 0; index < count; index++)
        {
            var document = fpdfview.FPDF_LoadDocument(request.PreparedPath, null) ?? throw new InvalidDataException("PDF cannot be reopened.");
            try
            {
                if (fpdfview.FPDF_GetPageCount(document) != count) throw new FileMetadataMismatchException();
                var page = fpdfview.FPDF_LoadPage(document, index) ?? throw new InvalidDataException("PDF page missing.");
                try
                {
                    double width = fpdfview.FPDF_GetPageWidthF(page), height = fpdfview.FPDF_GetPageHeightF(page);
                    if (!double.IsFinite(width) || !double.IsFinite(height) || width <= 0 || height <= 0)
                        throw new InvalidDataException("Invalid native PDF geometry.");
                    batch.Add(new(index, width, height, 72, 72, Pdf: PdfNativeGeometry.Read(page)));
                }
                finally { fpdfview.FPDF_ClosePage(page); }
            }
            finally { fpdfview.FPDF_CloseDocument(document); }
            if (batch.Count == SourcePreparationProtocol.BatchPages || index == count - 1)
            { publish(new("Pages", count, bytes, "PDF", batch.ToArray())); batch.Clear(); }
        }
        return count;
    }
    /// <summary>Отклоняет пустые, чрезмерные и несовпадающие источники до удержания графа страниц.</summary>
    private static void ValidateCount(int count, SourcePreparationRequest request)
    {
        if (count is < 1 or > SourcePreparationProtocol.MaximumPages || request.ExpectedPages > 0 && count != request.ExpectedPages)
            throw new FileMetadataMismatchException();
    }
    /// <summary>Уничтожает отложенно инициализированный PDFium только после освобождения всех дескрипторов документов и страниц запросов.</summary>
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        if (pdfInitialized) fpdfview.FPDF_DestroyLibrary();
    }
}
