using System.IO.Compression;
using System.Security.Cryptography;
using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Shared canonical BMP page generation for pure LibTiff output and the mixed raw TIFF container.</summary>
public static partial class BmpTiffDocumentOutputWriter
{
    /// <summary>Admits one selected raster intent; the owning writer separately validates all source paths/counts/budgets.</summary>
    internal static TiffSampleLayout ValidateRasterPage(NativeOutputPage page)
    {
        if (page.Page?.Raster is not { } raster || page.Crop is null || page.QuarterTurns is < 0 or > 3 ||
            !Enum.IsDefined(page.Annotations) || !Enum.IsDefined(page.Color)) throw new ArgumentException("Invalid BMP output page.");
        raster.Validate(page.Page); page.Crop.ValidateWithin(page.Page.Width, page.Page.Height, integralPixels: true);
        if (raster.Orientation != 1 || (page.Page.DpiX is null) != (page.Page.DpiY is null)) throw new UnsupportedDocumentFeaturesException();
        return Layout(page);
    }

    /// <summary>Validates all raster-note intent within a mixed plan while TIFF notes remain under their native writer's contract.</summary>
    internal static void ValidateRasterAnnotations(NativeOutputPlan plan) => ValidateAnnotations(plan);

    /// <summary>Confirms sealed source geometry and every selected annotation capability before either writer creates output.</summary>
    internal static void Preflight(BmpNativeOutputSource source, NativeOutputPage page, NativeOutputPlan plan,
        IAnnotationRasterizer? rasterizer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested(); source.Confirm(page.Page); _ = Geometry(page, 0);
        if (page.Edits.IsDefaultOrEmpty) return;
        if (page.Annotations == NativeAnnotationOutput.Keep) _ = WangNativeOutput.PrepareNewRaster(page, plan, token);
        else TiffBurnAnnotations.ForRaster(page, plan, rasterizer, token).Preflight(token);
    }

    /// <summary>Actual binary32 TIFF geometry used by mixed-container directory writing and closed-output verification.</summary>
    internal static NativeTiffPage OutputGeometry(NativeOutputPage page) => Geometry(page, 0).Tiff!;

    /// <summary>Streams one selected BMP page's deflated tiles directly into the caller's bounded raw TIFF, returning only offsets/lengths/digest.</summary>
    /// <remarks>The caller owns the output directory, source guard and final flush/disposal. No temporary container
    /// or whole page is created. Tile buffers are reused synchronously, and cancellation bounds every codec write.</remarks>
    internal static TiffPhysicalPageEncoder.Chunks WriteRaw(BmpNativeOutputSource source, NativeOutputPage page,
        NativeOutputPlan plan, Stream output, IAnnotationRasterizer? rasterizer, CancellationToken token, out byte[] digest)
    {
        var geometry = OutputGeometry(page); int across = (geometry.RawWidth + Tile - 1) / Tile, down = (geometry.RawHeight + Tile - 1) / Tile;
        var offsets = new uint[checked(across * down)]; var bytes = new uint[offsets.Length];
        using var bounded = new BoundedTiffOutputStream(output, plan.MaximumBytes, token);
        digest = EncodeTiles(source, page, plan, new byte[TileBytes], new byte[TileBytes], rasterizer, token, (tile, pixels) =>
        {
            if ((output.Position & 1) != 0) bounded.WriteByte(0);
            offsets[tile] = checked((uint)output.Position);
            using (var codec = new ZLibStream(bounded, CompressionLevel.Fastest, leaveOpen: true)) codec.Write(pixels);
            bytes[tile] = checked((uint)(output.Position - offsets[tile]));
        });
        return new(offsets, bytes, geometry.RawWidth, geometry.RawHeight);
    }

    /// <summary>Produces identical samples for both containers; the synchronous consumer must finish borrowing each tile before the next call.</summary>
    private static byte[] EncodeTiles(BmpNativeOutputSource source, NativeOutputPage intent, NativeOutputPlan plan,
        byte[] window, byte[] pixels, IAnnotationRasterizer? rasterizer, CancellationToken token, Action<int, byte[]> write)
    {
        var geometry = OutputGeometry(intent); var layout = Layout(intent);
        byte[] encoded = layout.Channels == 3 ? pixels : new byte[Tile * Tile * layout.Bits / 8];
        var burn = intent.Annotations == NativeAnnotationOutput.Burn && !intent.Edits.IsDefaultOrEmpty
            ? TiffBurnAnnotations.ForRaster(intent, plan, rasterizer, token) : null;
        var frame = burn is null ? null : new PageFrame(1, Tile, Tile, new byte[Tile * Tile * 4], 0);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int across = (geometry.RawWidth + Tile - 1) / Tile, down = (geometry.RawHeight + Tile - 1) / Tile;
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
}
