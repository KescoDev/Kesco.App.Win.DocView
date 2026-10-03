namespace DocView.Imaging.Contracts;

/// <summary>Private one-shot overlay request; base pixels then sequential encoded layers follow this bounded header.</summary>
public sealed record StampCompositionRequest(int Version, int Width, int Height, int PageCount, int LayerCount,
    StampPageSpace Page, AnnotationRasterTransform PageToFrame);
/// <summary>One layer's technical placement/transparency and byte count; encoded content is a separate binary payload.</summary>
public sealed record StampCompositionLayerHeader(StampPlacement Placement, bool InternalMark, int EncodedBytes);
/// <summary>Private composition result; only success carries a new opaque BGRA frame, with no base-file cache evidence.</summary>
public sealed record StampCompositionReply(int Version, int Width, int Height, int PageCount, int ByteCount,
    long ElapsedMilliseconds, string? Error = null);
/// <summary>One borrowed source from the caller-owned asynchronous producer; release it when enumeration advances.</summary>
/// <remarks>Memory stays immutable through the next MoveNext/disposal. Producer performs any authorized DB read;
/// no DB references or authority enter the worker. InternalMark selects the fixed client-artwork transparency.</remarks>
public sealed record EncodedStampLayer(StampPlacement Placement, bool InternalMark, ReadOnlyMemory<byte> Encoded);

/// <summary>Shared strict framing and allocation limits for sequential stamp composition, separate from file rendering.</summary>
public static class StampCompositionProtocol
{
    /// <summary>Distinct mode/version prevents an older worker from accepting overlay bytes as a plain page request.</summary>
    public const int Version = 1;
    /// <summary>Each JSON frame is small; image contents are raw binary, never JSON/base64.</summary>
    public const int MaximumHeaderBytes = 4096;
    /// <summary>Matches the existing bounded signature-review capacity without allowing unbounded worker loops.</summary>
    public const int MaximumLayers = 4096;
    /// <summary>Total encoded work budget per composition, not an instruction to buffer the entire input.</summary>
    public const long MaximumEncodedBytes = 64L * 1024 * 1024;

    /// <summary>Rejects impossible native geometry and unbounded allocations before base-frame input is read.</summary>
    public static void Validate(StampCompositionRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != Version || request.Width is < 1 or > PageProtocol.MaxDimension ||
            request.Height is < 1 or > PageProtocol.MaxDimension || (long)request.Width * request.Height > PageProtocol.MaxPixels ||
            request.PageCount < 1 || request.LayerCount is < 0 or > MaximumLayers ||
            request.Page is not { Width: > 0, Height: > 0 } page || !double.IsFinite(page.DpiX) || page.DpiX <= 0 ||
            !double.IsFinite(page.DpiY) || page.DpiY <= 0) throw new ArgumentException("Invalid stamp composition request.");
        request.PageToFrame.Validate();
    }
    /// <summary>Checks each header before allocating or sending encoded bytes; actual DPI/sample admission is the decoder's job.</summary>
    public static void Validate(StampCompositionLayerHeader layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (layer.EncodedBytes is < 1 or > StampBitmapProtocol.MaximumEncodedBytes ||
            layer.Placement is null || layer.Placement.SavedPageRotation is not (0 or 90 or 180 or 270))
            throw new ArgumentException("Invalid stamp composition layer.");
    }
}
