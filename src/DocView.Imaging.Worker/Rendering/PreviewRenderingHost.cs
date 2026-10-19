using DocView.Imaging.Rasterization;

namespace DocView.Imaging.Worker;

/// <summary>Worker composition boundary for optional hardware rendering; native output never uses this factory.</summary>
internal static class PreviewRenderingHost
{
    /// <summary>Returns a thread-owned lazy renderer; parent CPU recovery flag suppresses even driver initialization.</summary>
    internal static SkiaPreviewRenderer Create() => new(
        () => OperatingSystem.IsWindows() ? WindowsWglContext.TryCreate() : null,
        enabled: !string.Equals(Environment.GetEnvironmentVariable("DOCVIEW_RENDER_BACKEND"), "cpu", StringComparison.OrdinalIgnoreCase));
}
