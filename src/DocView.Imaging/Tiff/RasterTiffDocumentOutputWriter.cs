using System.Collections.Immutable;
using System.Security.Cryptography;
using DocView.Imaging.TiffCodec;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Подготавливает выбранные канонические BMP и допустимые JPEG как страницы TIFF через общий ограниченный плиточный путь.</summary>
/// <remarks>Used only by NativeOutputHost, under the existing job/deadline and caller-registered output
/// ownership. BMP needs no full source raster; JPEG reuses one bounded native decode scratch. No intermediate files or UI/DB access. Each tile is compared by decoded
/// sample digest after closing/reopening output. This is private preparation, not B13 archive publication.
/// New notes use the common Wang writer for Keep or the borrowed compositor for explicit Burn. Unknown
/// BMP colour/alpha/depth and unrepresentable annotation capabilities fail before output creation.</remarks>
public static partial class RasterTiffDocumentOutputWriter
{
    private const int Tile = 256, TileBytes = Tile * Tile * 3;

    /// <summary>Возвращает подтверждение закрытого результата после допуска источника, ограниченной записи и независимого декодирования TIFF.</summary>
    public static PreparedNativeOutput Prepare(NativeOutputPlan plan, CancellationToken token = default, IAnnotationRasterizer? rasterizer = null,
        INativeRasterPixelDecoder? rasterPixels = null)
    {
        Validate(plan); token.ThrowIfCancellationRequested();
        var sources = new IRasterTiffOutputSource?[plan.Sources.Length]; byte[] buffer = new byte[128 * 1024];
        using var scratch = new RasterTiffDecodeBuffer(plan);
        var pages = ImmutableArray.CreateBuilder<NativeEditingPage>(plan.Pages.Length); var digests = new byte[plan.Pages.Length][];
        var tags = new TagEvidence?[plan.Pages.Length];
        try
        {
            IRasterTiffOutputSource Borrow(int index) => sources[index] ??= RasterTiffOutputSource.Open(plan.Sources[index], buffer, rasterPixels, scratch, token);
            foreach (var page in plan.Pages)
            {
                Preflight(Borrow(page.Source), page, plan, rasterizer, token);
            }
            using (var output = new FileStream(plan.OutputPath, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, buffer.Length))
            {
                using (var tiff = Tiff.ClientOpen("DocView-private-output", "wl", output, new BoundedStream(plan.MaximumBytes, token)) ??
                    throw new IOException("TIFF conversion output could not be created."))
                {
                    byte[] window = new byte[TileBytes], pixels = new byte[TileBytes];
                    for (int index = 0; index < plan.Pages.Length; index++)
                    {
                        token.ThrowIfCancellationRequested(); var intent = plan.Pages[index]; var geometry = Geometry(intent, index);
                        var layout = Layout(intent);
                        SetTags(tiff, geometry.Tiff!, layout, index, plan.Pages.Length);
                        tags[index] = WriteAnnotations(tiff, intent, plan, token);
                        digests[index] = EncodeTiles(Borrow(intent.Source), intent, plan, window, pixels, rasterizer, token,
                            (tile, encoded) => { if (tiff.WriteEncodedTile(tile, encoded, encoded.Length) < 0) throw new IOException("TIFF conversion tile write failed."); });
                        if (!tiff.WriteDirectory()) throw new IOException("TIFF conversion directory write failed.");
                        pages.Add(geometry);
                    }
                }
                token.ThrowIfCancellationRequested(); output.Flush(flushToDisk: true);
            }
            return Reopen(plan, pages.MoveToImmutable(), digests, tags, buffer, token);
        }
        finally { foreach (var source in sources) source?.Dispose(); }
    }

    /// <summary>Допускает ограниченные BMP/JPEG и явные правила слоёв до создания закрытого результата.</summary>
    private static void Validate(NativeOutputPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        if (plan.Format != "TIF" || plan.Sources.IsDefaultOrEmpty || plan.Sources.Length > NativeOutputProtocol.MaximumSources ||
            plan.Pages.IsDefaultOrEmpty || plan.Pages.Length > short.MaxValue || plan.MaximumBytes is < 8 or > SourcePreparationProtocol.MaximumSourceBytes ||
            !PrivatePath(plan.OutputPath)) throw new ArgumentException("Invalid raster TIFF output plan.");
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase); long total = 0;
        foreach (var source in plan.Sources)
        {
            if (source is null || !PrivatePath(source.FilePath) || !paths.Add(Path.GetFullPath(source.FilePath)) ||
                source.ExpectedPages != 1 || source.ExpectedBytes is < 4 or > SourcePreparationProtocol.MaximumSourceBytes ||
                source.Sha256?.Length != 64 || source.Sha256.Any(value => !char.IsAsciiHexDigit(value))) throw new ArgumentException("Invalid raster output source.");
            string? format = NativeSourceFormat.FromPath(source.FilePath);
            if (format is not ("BMP" or "JPG" or "PNG") || format == "BMP" && source.ExpectedBytes < 54 ||
                format is "JPG" or "PNG" && source.ExpectedBytes > NativeRasterDecodeLimits.MaximumEncodedBytes(format)) throw new UnsupportedDocumentFeaturesException();
            total += source.ExpectedBytes;
        }
        if (total > 4L * 1024 * 1024 * 1024 || paths.Contains(Path.GetFullPath(plan.OutputPath))) throw new ArgumentException("Invalid raster output ownership.");
        long jpegIncludedBytes = 0, pngIncludedBytes = 0;
        foreach (var page in plan.Pages)
        {
            if (page is null || page.Source < 0 || page.Source >= plan.Sources.Length) throw new ArgumentException("Invalid raster output page.");
            ValidateRasterPage(page);
            if (NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath) == "JPG" &&
                (jpegIncludedBytes += plan.Sources[page.Source].ExpectedBytes) > PdfJpegSource.MaximumIncludedBytes)
                throw new UnsupportedDocumentFeaturesException();
            if (NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath) == "PNG" &&
                (pngIncludedBytes += plan.Sources[page.Source].ExpectedBytes) > NativePngColorAdmission.MaximumIncludedBytes)
                throw new UnsupportedDocumentFeaturesException();
        }
        ValidateAnnotations(plan);
    }

    private static bool PrivatePath(string? path) => !string.IsNullOrWhiteSpace(path) && path.Length <= 2048 && Path.IsPathFullyQualified(path);

    /// <summary>Записывает фактическую плотность TIFF binary32 без изменения исходных пикселей и выдумывания отсутствующих физических измерений.</summary>
    private static NativeEditingPage Geometry(NativeOutputPage page, int index)
    {
        bool transpose = page.QuarterTurns % 2 != 0;
        int width = (int)(transpose ? page.Crop.Height : page.Crop.Width), height = (int)(transpose ? page.Crop.Width : page.Crop.Height);
        double? Density(double? value)
        {
            if (value is null) return null;
            float actual = (float)value.Value;
            return float.IsFinite(actual) && actual > 0 ? actual : throw new UnsupportedDocumentFeaturesException();
        }
        double? x = Density(transpose ? page.Page.DpiY : page.Page.DpiX), y = Density(transpose ? page.Page.DpiX : page.Page.DpiY);
        return new(index, width, height, x, y, new(width, height, 1, x, y, 2));
    }

    /// <summary>Задаёт явные отсчёты, компоновку и физические сведения каждой перезаписываемой страницы; исходные строки не добавляются в теги TIFF.</summary>
    private static void SetTags(Tiff file, NativeTiffPage geometry, TiffSampleLayout layout, int index, int count)
    {
        void Set(TiffTag tag, params object[] values)
        { if (!file.SetField(tag, values)) throw new IOException("TIFF conversion tag write failed."); }
        Set(TiffTag.IMAGEWIDTH, geometry.RawWidth); Set(TiffTag.IMAGELENGTH, geometry.RawHeight);
        Set(TiffTag.BITSPERSAMPLE, layout.Bits); Set(TiffTag.SAMPLESPERPIXEL, layout.Channels); Set(TiffTag.PHOTOMETRIC, (Photometric)layout.Photometric);
        Set(TiffTag.PLANARCONFIG, PlanarConfig.CONTIG); Set(TiffTag.SAMPLEFORMAT, SampleFormat.UINT);
        Set(TiffTag.ORIENTATION, Orientation.TOPLEFT); Set(TiffTag.COMPRESSION, Compression.ADOBE_DEFLATE);
        Set(TiffTag.TILEWIDTH, Tile); Set(TiffTag.TILELENGTH, Tile); Set(TiffTag.RESOLUTIONUNIT, ResUnit.INCH);
        if (geometry.XResolution is { } x) Set(TiffTag.XRESOLUTION, (float)x);
        if (geometry.YResolution is { } y) Set(TiffTag.YRESOLUTION, (float)y);
        Set(TiffTag.SUBFILETYPE, FileType.PAGE); Set(TiffTag.PAGENUMBER, index, count);
    }

    /// <summary>Читает только обратный исходный прямоугольник одной выходной плитки, включая четверти оборота без позиционирования файла на каждый пиксель.</summary>
    private static void FillTile(IRasterTiffOutputSource source, NativeOutputPage intent, int left, int top, int width, int height,
        byte[] window, byte[] pixels, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); Array.Clear(pixels);
        int columns = Math.Min(Tile, width - left), rows = Math.Min(Tile, height - top);
        (int X, int Y) Map(int x, int y) => NativePixelGeometry.ToNormalizedSource(intent.Crop, intent.QuarterTurns, x, y);
        var first = Map(left, top); var last = Map(left + columns - 1, top + rows - 1);
        int x0 = Math.Min(first.X, last.X), y0 = Math.Min(first.Y, last.Y);
        int sourceWidth = Math.Abs(first.X - last.X) + 1, sourceHeight = Math.Abs(first.Y - last.Y) + 1;
        source.ReadWindow(x0, y0, sourceWidth, sourceHeight, window, token);
        for (int y = 0; y < rows; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < columns; x++)
            {
                var point = Map(left + x, top + y); int input = ((point.Y - y0) * sourceWidth + point.X - x0) * 3;
                int output = (y * Tile + x) * 3;
                pixels[output] = window[input + 2]; pixels[output + 1] = window[input + 1]; pixels[output + 2] = window[input];
            }
        }
    }

    /// <summary>Независимо от читателя BMP декодирует записанные плитки и проверяет точные хеши отсчётов до выдачи квитанции.</summary>
    private static PreparedNativeOutput Reopen(NativeOutputPlan plan, ImmutableArray<NativeEditingPage> expected,
        byte[][] digests, TagEvidence?[] tags, byte[] hashBuffer, CancellationToken token)
    {
        using var guard = File.Open(plan.OutputPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (guard.Length is < 8 || guard.Length > plan.MaximumBytes) throw new FileMetadataMismatchException();
        using var file = Tiff.Open(plan.OutputPath, "r") ?? throw new FileMetadataMismatchException();
        if (file.NumberOfDirectories() != expected.Length || !file.SetDirectory(0)) throw new FileMetadataMismatchException();
        byte[] pixels = new byte[TileBytes];
        for (int index = 0; index < expected.Length; index++)
        {
            token.ThrowIfCancellationRequested(); var page = expected[index];
            double? Density(TiffTag tag) => file.GetField(tag)?[0].ToDouble();
            var actual = new NativeTiffPage(file.GetField(TiffTag.IMAGEWIDTH)?[0].ToInt() ?? 0, file.GetField(TiffTag.IMAGELENGTH)?[0].ToInt() ?? 0,
                file.GetFieldDefaulted(TiffTag.ORIENTATION)[0].ToInt(), Density(TiffTag.XRESOLUTION), Density(TiffTag.YRESOLUTION), file.GetFieldDefaulted(TiffTag.RESOLUTIONUNIT)[0].ToInt());
            var layout = Layout(plan.Pages[index]); int bytes = Tile * Tile * layout.Channels * layout.Bits / 8;
            if (actual != page.Tiff || TiffSampleLayout.Read(file) != layout ||
                file.GetField(TiffTag.TILEWIDTH)?[0].ToInt() != Tile || file.GetField(TiffTag.TILELENGTH)?[0].ToInt() != Tile || !file.IsTiled())
                throw new FileMetadataMismatchException();
            int count = ((int)page.Width + Tile - 1) / Tile * (((int)page.Height + Tile - 1) / Tile);
            if (file.NumberOfTiles() != count) throw new FileMetadataMismatchException();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            for (int tile = 0; tile < count; tile++)
            {
                token.ThrowIfCancellationRequested();
                if (file.ReadEncodedTile(tile, pixels, 0, bytes) != bytes) throw new FileMetadataMismatchException();
                hash.AppendData(pixels.AsSpan(0, bytes));
            }
            if (!hash.GetHashAndReset().AsSpan().SequenceEqual(digests[index])) throw new FileMetadataMismatchException();
            VerifyAnnotations(guard, file.CurrentDirOffset(), tags[index], token);
            if (index < expected.Length - 1 && !file.ReadDirectory()) throw new FileMetadataMismatchException();
        }
        return new(guard.Length, ClassicTiffOutputSource.Hash(guard, hashBuffer, token), expected.Length, false, expected);
    }

    /// <summary>Заимствует исключительный FileStream вызывающей стороны; ограничивает каждую запись и позиционирование библиотеки, оставляя окончательный сброс и освобождение владельцу.</summary>
    private sealed class BoundedStream(long maximum, CancellationToken token) : TiffStream
    {
        public override void Write(object clientData, byte[] buffer, int offset, int count)
        {
            token.ThrowIfCancellationRequested(); var stream = (Stream)clientData;
            if (count < 0 || stream.Position > maximum - count) throw new UnsupportedDocumentFeaturesException();
            base.Write(clientData, buffer, offset, count);
        }
        public override long Seek(object clientData, long offset, SeekOrigin origin)
        {
            token.ThrowIfCancellationRequested(); var stream = (Stream)clientData;
            long position = checked(offset + (origin switch { SeekOrigin.Begin => 0, SeekOrigin.Current => stream.Position, SeekOrigin.End => stream.Length, _ => throw new ArgumentException("Invalid TIFF seek origin.") }));
            if (position < 0 || position > maximum) throw new UnsupportedDocumentFeaturesException();
            return stream.Seek(position, SeekOrigin.Begin);
        }
        public override void Close(object clientData) { /* Вызывающий владеет окончательными долговременной записью и освобождением, включая очистку при ошибке. */ }
    }
}
