using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Platform context borrowed exclusively by the portable preview renderer inside its isolated worker.</summary>
/// <remarks>The factory transfers ownership on success. Create, use and dispose on one OS thread. Implementations
/// must reject software-only devices and keep the native context current for all Skia calls. A future EGL/Metal
/// adapter belongs here, not in WPF, Application or the imaging contracts assembly.</remarks>
public interface ISkiaGpuContext : IDisposable
{
    /// <summary>Owned Skia context, valid only while this platform context is current.</summary>
    GRContext Context { get; }
    /// <summary>Rebinds the context and reports a detected lost/unavailable device.</summary>
    bool MakeCurrent();
}

