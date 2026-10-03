namespace DocView.Imaging.Contracts;

/// <summary>One private selected-stamp decode request; encoded bytes follow the bounded header as raw binary.</summary>
/// <remarks>InternalMark selects the verified DSP white key; ordinary stamps use bottom-left RGB. This technical
/// switch grants no signature/DB authority. The parent closes stdin after exactly EncodedBytes.</remarks>
public sealed record StampBitmapRequest(int Version, int EncodedBytes, bool InternalMark);
/// <summary>Bounded private reply followed by straight-alpha BGRA; failure replies carry no pixels or diagnostic content.</summary>
public sealed record StampBitmapReply(int Version, int Width, int Height, double DpiX, double DpiY, int ByteCount,
    long DecodeMilliseconds, string? Error = null);
/// <summary>One caller-owned stamp rendition with actual physical density; no file path or UI/native handle.</summary>
/// <remarks>Worker mutates private pixels during decode only. After transfer callers borrow immutable pixels;
/// placement and compositor own their display references and release them on replacement/close.</remarks>
public sealed record StampBitmap(AnnotationRasterImage Image, double DpiX, double DpiY);

/// <summary>Versioned selected-stamp memory/stdio limits shared by Application, parent transport and isolated worker.</summary>
public static class StampBitmapProtocol
{
    /// <summary>One-shot wire version; older modes cannot silently interpret this input as a document page.</summary>
    public const int Version = 1;
    /// <summary>Small JSON metadata frame; bitmap contents never become base64 or logged JSON.</summary>
    public const int MaximumHeaderBytes = 4096;
    /// <summary>Encoded source bound before allocation/read on either side.</summary>
    public const int MaximumEncodedBytes = 8 * 1024 * 1024;
    /// <summary>Rejects wrong versions/oversized payloads before reading any private bitmap bytes.</summary>
    public static void Validate(StampBitmapRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != Version || request.EncodedBytes is < 1 or > MaximumEncodedBytes)
            throw new ArgumentException("Invalid stamp decode request.");
    }
}
