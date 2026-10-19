namespace DocView.Imaging.Contracts;

/// <summary>Original single-raster dimensions/orientation, without a pixel buffer, density assumptions or native handles.</summary>
public sealed record RasterEncodedPage(int Width, int Height, int Orientation)
{
    /// <summary>Source allocation admission, independent of the smaller viewport pixel budget.</summary>
    public const int MaximumPixels = 32_000_000;
    /// <summary>Rejects unsupported source allocations before asking the codec for any decoded pixels.</summary>
    public void Validate()
    {
        if (Width is < 1 or > 200000 || Height is < 1 or > 200000 || (long)Width * Height > MaximumPixels || Orientation is < 1 or > 8)
            throw new NotSupportedException("Raster source exceeds supported geometry.");
    }
}

/// <summary>Worker-only portable local-raster codec, isolated from the UI and from native output fidelity decisions.</summary>
/// <remarks>Single synchronous call at a time in the parent's finite job/process deadline. Caller retains an
/// immutable read lease; backend owns and closes its streams/codecs/pins. Inspect never decodes pixels. Render
/// transfers one opaque bounded BGRA display buffer, retaining no cache. No method modifies the input file.</remarks>
public interface IRasterPageDecoder
{
    /// <summary>Checks actual codec and single-frame metadata; unsupported animated/multiframe content fails explicitly.</summary>
    RasterEncodedPage Inspect(string filePath, string expectedFormat);
    /// <summary>Decodes and samples the captured source crop/orientation into a white-backed sRGB viewport.</summary>
    PageFrame Render(PageRequest request);
}
