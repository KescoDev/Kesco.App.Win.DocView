using DocView.Imaging.Contracts;

namespace DocView.Imaging;

/// <summary>Owned sealed raster source borrowed sequentially by native TIFF tiles or PDF source-row embedding.</summary>
/// <remarks>BMP reads bounded file windows; JPEG/PNG borrow one writer-scoped decode scratch. No authority,
/// display frame or cache enters this contract. Writer releases page pixels in finally and disposes all
/// source guards only after closed-output verification. The PDF writer borrows normalized rows through
/// the source's IRasterMonochromeSource contract; it does not use preview samples. Streams/buffers cannot be used concurrently.</remarks>
internal interface IRasterTiffOutputSource : IDisposable
{
    /// <summary>Whether the source has a shared preview/native monochrome contract; false forbids output-only conversion.</summary>
    bool SupportsMonochrome { get; }
    /// <summary>Rechecks captured native geometry/density against the sealed source before output creation.</summary>
    void Confirm(NativeEditingPage page);
    /// <summary>Fills a borrowed top-down normalized BGR window of at most 256×256 samples.</summary>
    void ReadWindow(int left, int top, int columns, int rows, byte[] target, CancellationToken token);
    /// <summary>Ends one page's pixel borrow on success/error/cancellation; source guard remains owned through reopen.</summary>
    void ReleasePixels();
}

/// <summary>One lazily allocated native decode scratch per TIFF/PDF writer or preview, reused across selected JPEG/PNG pages.</summary>
internal sealed class RasterTiffDecodeBuffer : IDisposable
{
    private readonly int capacity;
    private byte[]? pixels;
    private bool disposed;

    /// <summary>One writer's maximum selected JPEG/PNG allocation, determined only after all plan facts have been validated.</summary>
    internal RasterTiffDecodeBuffer(NativeOutputPlan plan) : this(plan.Pages
        .Where(page => NativeSourceFormat.FromPath(plan.Sources[page.Source].FilePath) is "JPG" or "PNG")
        .Select(page => checked(page.Page.Raster!.RawWidth * page.Page.Raster.RawHeight * 4)).DefaultIfEmpty(0).Max())
    { }

    /// <summary>One render's exact decoded allocation; zero capacity is allowed only for a writer with no decoded raster source.</summary>
    internal RasterTiffDecodeBuffer(int capacity)
    {
        if (capacity < 0 || capacity > RasterEncodedPage.MaximumPixels * 4) throw new UnsupportedDocumentFeaturesException();
        this.capacity = capacity;
    }

    /// <summary>Lends one exact prefix for native decode; the caller must finish its page before another source borrows the same memory.</summary>
    internal Memory<byte> Borrow(int bytes)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (bytes < 1 || bytes > capacity || capacity > RasterEncodedPage.MaximumPixels * 4)
            throw new UnsupportedDocumentFeaturesException();
        pixels ??= new byte[capacity]; return pixels.AsMemory(0, bytes);
    }

    /// <summary>Clears private samples at writer teardown, drops the only scratch owner and never enters the display/full-page cache.</summary>
    public void Dispose() { if (disposed) return; disposed = true; if (pixels is not null) Array.Clear(pixels); pixels = null; }
}

/// <summary>Selects an exact source adapter after plan validation; no format fallback or temporary intermediary.</summary>
internal static class RasterTiffOutputSource
{
    /// <summary>Transfers one sealed adapter after validation; caller owns the guard and the separate shared scratch.</summary>
    internal static IRasterTiffOutputSource Open(NativeOutputSource source, byte[] buffer, INativeRasterPixelDecoder? decoder,
        RasterTiffDecodeBuffer scratch, CancellationToken token) => NativeSourceFormat.FromPath(source.FilePath) switch
        {
            "BMP" => BmpNativeOutputSource.Open(source, buffer, token),
            "JPG" or "PNG" when decoder is not null => DecodedRasterNativeSource.Open(source, buffer, decoder, scratch, token),
            _ => throw new UnsupportedDocumentFeaturesException()
        };
}
