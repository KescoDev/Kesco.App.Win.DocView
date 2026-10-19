using DocView.Imaging.TiffCodec;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Общее создание страниц BMP/JPEG для чистого вывода LibTiff и смешанного контейнера исходного TIFF.</summary>
public static partial class RasterTiffDocumentOutputWriter
{
    /// <summary>Допускает выбранное растровое намерение; владелец записи отдельно проверяет все пути, количества и пределы источников.</summary>
    internal static TiffSampleLayout ValidateRasterPage(NativeOutputPage page)
    {
        if (page.Page?.Raster is not { } raster || page.Crop is null || page.QuarterTurns is < 0 or > 3 ||
            !Enum.IsDefined(page.Annotations) || !Enum.IsDefined(page.Color)) throw new ArgumentException("Invalid BMP output page.");
        raster.Validate(page.Page); page.Crop.ValidateWithin(page.Page.Width, page.Page.Height, integralPixels: true);
        if ((page.Page.DpiX is null) != (page.Page.DpiY is null)) throw new UnsupportedDocumentFeaturesException();
        return Layout(page);
    }

    /// <summary>Проверяет все намерения растровых заметок смешанного плана, оставляя заметки TIFF под контрактом их средства записи формата.</summary>
    internal static void ValidateRasterAnnotations(NativeOutputPlan plan) => ValidateAnnotations(plan);

    /// <summary>Подтверждает защищённую геометрию источника и поддержку всех выбранных аннотаций до создания результата любым средством записи.</summary>
    internal static void Preflight(IRasterTiffOutputSource source, NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); source.Confirm(page.Page); _ = Geometry(page, 0);
        if (!source.SupportsMonochrome && NativePixelColorConversion.IsMonochrome(page.Color)) throw new UnsupportedDocumentFeaturesException();
        if (page.Edits.IsDefaultOrEmpty) return;
        page = LayerIntent(page);
        if (page.Annotations == NativeAnnotationOutput.Keep) _ = WangNativeOutput.PrepareNewRaster(page, plan, token);
        else TiffBurnAnnotations.ForRaster(page, plan, rasterizer, token).Preflight(token);
    }

    /// <summary>Фактическая геометрия TIFF binary32 для записи директорий смешанного контейнера и проверки закрытого результата.</summary>
    internal static NativeTiffPage OutputGeometry(NativeOutputPage page) => Geometry(page, 0).Tiff!;

    /// <summary>Переносит новые растровые слои на уже нормализованную по EXIF пиксельную сетку без изменения зафиксированных сведений и повторного EXIF-преобразования заметок.</summary>
    /// <remarks>Only used after sealed source Confirm, for ordinal-free Wang/Burn helper input. Actual source
    /// admission retains raw orientation/density. New layer bounds and XY DPI already use normalized coordinates.</remarks>
    internal static NativeOutputPage LayerIntent(NativeOutputPage page) => page.Page.Raster?.Orientation == 1 ? page : page with
    {
        Page = page.Page with { Raster = new((int)page.Page.Width, (int)page.Page.Height, 1, page.Page.DpiX, page.Page.DpiY) }
    };

    /// <summary>Передаёт сжатые Deflate плитки выбранной растровой страницы прямо в ограниченный необработанный TIFF вызывающей стороны, возвращая только смещения, длины и хеш.</summary>
    /// <remarks>The caller owns the output directory, source guard and final flush/disposal. No temporary container
    /// or whole page is created. Tile buffers are reused synchronously, and cancellation bounds every codec write.</remarks>
    internal static TiffPhysicalPageEncoder.Chunks WriteRaw(IRasterTiffOutputSource source, NativeOutputPage page,
        NativeOutputPlan plan, Stream output, IAnnotationRasterizer? rasterizer, CancellationToken token, out byte[] digest)
    {
        var geometry = OutputGeometry(page); int across = (geometry.RawWidth + Tile - 1) / Tile, down = (geometry.RawHeight + Tile - 1) / Tile;
        var offsets = new uint[checked(across * down)]; var bytes = new uint[offsets.Length];
        using var bounded = new BoundedTiffOutputStream(output, plan.MaximumBytes, token);
        digest = EncodeTiles(source, page, plan, new byte[TileBytes], new byte[TileBytes], rasterizer, token, (tile, pixels) =>
        {
            if ((output.Position & 1) != 0) bounded.WriteByte(0);
            offsets[tile] = checked((uint)output.Position);
            var layout = Layout(page);
            Tiff.EncodeDeflateTile(bounded, pixels, layout.Bits, layout.Channels, Tile);
            bytes[tile] = checked((uint)(output.Position - offsets[tile]));
        });
        return new(offsets, bytes, geometry.RawWidth, geometry.RawHeight);
    }

    /// <summary>Создаёт одинаковые отсчёты для обоих контейнеров; синхронный потребитель завершает заимствование каждой плитки до следующего вызова.</summary>
    private static byte[] EncodeTiles(IRasterTiffOutputSource source, NativeOutputPage intent, NativeOutputPlan plan,
        byte[] window, byte[] pixels, IAnnotationRasterizer? rasterizer, CancellationToken token, Action<int, byte[]> write)
    {
        var geometry = OutputGeometry(intent); var layout = Layout(intent);
        byte[] encoded = layout.Channels == 3 ? pixels : new byte[Tile * Tile * layout.Bits / 8];
        var burn = intent.Annotations == NativeAnnotationOutput.Burn && !intent.Edits.IsDefaultOrEmpty
            ? TiffBurnAnnotations.ForRaster(LayerIntent(intent), plan, rasterizer, token) : null;
        var frame = burn is null ? null : new PageFrame(1, Tile, Tile, new byte[Tile * Tile * 4], 0);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int across = (geometry.RawWidth + Tile - 1) / Tile, down = (geometry.RawHeight + Tile - 1) / Tile;
        try
        {
            for (int tile = 0; tile < across * down; tile++)
            {
                int left = tile % across * Tile, top = tile / across * Tile;
                int columns = Math.Min(Tile, geometry.RawWidth - left), rows = Math.Min(Tile, geometry.RawHeight - top);
                FillTile(source, intent, left, top, geometry.RawWidth, geometry.RawHeight, window, pixels, token);
                ConvertBase(pixels, intent.Color, columns, rows, token);
                if (burn is not null) BurnTile(burn, frame!, pixels, left, top, columns, rows, token);
                if (layout.Channels == 1) PackMonochrome(pixels, encoded, layout.Bits, columns, rows, token);
                digest.AppendData(encoded); write(tile, encoded);
            }
            return digest.GetHashAndReset();
        }
        finally { source.ReleasePixels(); }
    }
}
