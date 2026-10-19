namespace DocView.Imaging.Contracts;

/// <summary>Worker-only opaque sample decoder for admitted native raster conversion, separate from display rendition.</summary>
/// <remarks>The native writer owns a sealed seekable stream and one bounded shared BGRA8 scratch buffer.
/// Adapter borrows them for one synchronous call, owns/disposes its codec/stream wrappers/pins, and never
/// resamples, applies EXIF rotation, premultiplies or substitutes a display frame. Container/color/profile
/// admission belongs to Imaging before Decode. Parent job/deadline bounds non-cooperative native work;
/// caller observes errors and discards partial pixels. Calls must not overlap on the borrowed stream/buffer.</remarks>
public interface INativeRasterPixelDecoder
{
    /// <summary>Inspects true single-frame raw geometry/orientation without allocating a full decoded page; stream remains caller-owned.</summary>
    RasterEncodedPage Inspect(Stream source, string expectedFormat);
    /// <summary>Fills exactly width×height×4 borrowed BGRA8 bytes at native size; failure transfers no valid partial result.</summary>
    void Decode(Stream source, string expectedFormat, RasterEncodedPage expected, Memory<byte> target, CancellationToken token);
}

/// <summary>Shared encoded-source admission for native sample decoding; protects both adapters and callers before codec allocation.</summary>
public static class NativeRasterDecodeLimits
{
    /// <summary>Existing baseline/progressive JPEG capability, independent of TIFF's larger source limit.</summary>
    public const long MaximumJpegBytes = 16 * 1024 * 1024;
    /// <summary>Static PNG8 native capability under the worker memory/deadline, including possible encoded stream snapshots.</summary>
    public const long MaximumPngBytes = 64 * 1024 * 1024;
    /// <summary>Admits only implemented formats; never guesses a broader decoder/metadata capability.</summary>
    public static long MaximumEncodedBytes(string format) => format switch
    { "JPG" => MaximumJpegBytes, "PNG" => MaximumPngBytes, _ => throw new NotSupportedException("Unsupported native raster encoding.") };
}
