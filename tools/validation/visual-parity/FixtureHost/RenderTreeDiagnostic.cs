using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

internal static partial class Program
{
    // Separates an offscreen rendering of the actual live tree from a physical-screen capture.
    // It never changes process RenderMode, DPI, layout, editor state or foreground.
    private static void CaptureRenderTreeDiagnostic(Window window, string output)
    {
        if (window.Content is not FrameworkElement content || !content.IsLoaded || !content.IsVisible)
            throw new InvalidOperationException("Actual shown product content is required for render diagnosis.");
        var dpi = VisualTreeHelper.GetDpi(content);
        double width = content.ActualWidth * dpi.DpiScaleX, height = content.ActualHeight * dpi.DpiScaleY;
        if (!double.IsFinite(width) || !double.IsFinite(height) || width < 1 || height < 1 || width > 4096 || height > 4096)
            throw new InvalidOperationException("Render diagnostic geometry outside its bounded allocation.");
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(width), (int)Math.Ceiling(height),
            96 * dpi.DpiScaleX, 96 * dpi.DpiScaleY, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using (var stream = new FileStream(Path.Combine(output, "offscreen-live-tree.png"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
            encoder.Save(stream);
        using var receipt = new FileStream(Path.Combine(output, "render-diagnostic.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
        JsonSerializer.Serialize(receipt, new
        {
            Pid = Environment.ProcessId, WindowHandle = new WindowInteropHelper(window).Handle.ToInt64(),
            ObservedUtc = DateTimeOffset.UtcNow, ProcessRenderMode = System.Windows.Media.RenderOptions.ProcessRenderMode.ToString(),
            RenderingTier = RenderCapability.Tier >> 16, Environment.UserInteractive, SessionId = System.Diagnostics.Process.GetCurrentProcess().SessionId,
            TargetDpiScaleX = dpi.DpiScaleX, TargetDpiScaleY = dpi.DpiScaleY, bitmap.PixelWidth, bitmap.PixelHeight,
            ActualContentWidth = content.ActualWidth, ActualContentHeight = content.ActualHeight,
            content.IsMeasureValid, content.IsArrangeValid, IsOffscreenTreeDiagnostic = true,
            IsPhysicalScreenCapture = false, NormalApplicationComposition = false, VisualAcceptance = false,
            Scope = "Actual live WPF tree rendered offscreen at its observed DPI after initial readiness; diagnostic only. Compare separately with the root-owned physical-screen capture. No renderer/DPI/layout/foreground changes."
        }, new JsonSerializerOptions { WriteIndented = true });
    }
}
