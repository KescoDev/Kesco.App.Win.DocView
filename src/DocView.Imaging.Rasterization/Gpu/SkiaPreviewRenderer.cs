using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Необязательная отрисовка просмотра GPU во владении рабочего процесса с атомарным переходом на CPU и ограниченными ресурсами.</summary>
/// <remarks>Only the worker's owning thread may call it. Factory/context initialization is lazy; all native calls
/// are bounded externally by the process job/deadline. No background thread or frame cache is created. Raster
/// codecs keep borrowed source pixels pinned through the complete synchronous draw/readback. Native save/output
/// never uses this class. A failed GPU call never publishes pixels; the caller redraws the complete CPU frame.</remarks>
public sealed class SkiaPreviewRenderer : IPreviewPixelAccelerator, IDisposable
{
    private readonly Func<ISkiaGpuContext?> factory;
    private readonly int thread = Environment.CurrentManagedThreadId;
    private ISkiaGpuContext? gpu;
    private bool attempted, disabled, disposed;

    /// <summary>Владеет контекстами платформенной фабрики. Режим только CPU её не вызывает.</summary>
    public SkiaPreviewRenderer(Func<ISkiaGpuContext?> factory, bool enabled = true)
    { this.factory = factory ?? throw new ArgumentNullException(nameof(factory)); disabled = !enabled; }

    /// <summary>Последний диагностический результат из замкнутого набора; рабочий процесс передаёт его структурированному журналу родителя.</summary>
    public PreviewAccelerationOutcome Outcome { get; private set; }

    /// <summary>Очищает диагностику запроса, сохраняя успешно проверенный контекст либо признак отказавшего устройства.</summary>
    public void BeginRequest() { Verify(); Outcome = PreviewAccelerationOutcome.NotAttempted; }

    /// <summary>Рисует полную замену в исключительный закреплённый выходной буфер, используя CPU при недоступности GPU.</summary>
    /// <remarks>The callback must be deterministic, repeatable and borrow resources valid until return. It must
    /// fully describe the frame over white; it may run twice on failure. Partial GPU readback is overwritten by
    /// the complete CPU redraw. The caller owns both buffers and their pin lifetime.</remarks>
    internal void Draw(SKImageInfo info, IntPtr target, int sourceWidth, int sourceHeight, Action<SKCanvas> draw)
    {
        if (TryDraw(info, target, sourceWidth, sourceHeight, draw)) return;
        using var surface = SKSurface.Create(info, target, checked(info.Width * 4)) ??
            throw new NotSupportedException("CPU preview surface unavailable.");
        surface.Canvas.Clear(SKColors.White); draw(surface.Canvas); surface.Canvas.Flush();
    }

    /// <summary>Использует новую цель GPU и синхронное ограниченное чтение результата. Входной буфер никогда не становится назначением.</summary>
    private bool TryDraw(SKImageInfo info, IntPtr target, int sourceWidth, int sourceHeight, Action<SKCanvas> draw)
    {
        Verify();
        if (info.Width is < 1 or > PageProtocol.MaxDimension || info.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)info.Width * info.Height > PageProtocol.MaxPixels) throw new ArgumentException("Invalid GPU preview bounds.");
        if (!EnsureContext()) return false;
        try
        {
            if (!gpu!.MakeCurrent() || gpu.Context.IsAbandoned) throw new InvalidOperationException("GPU context unavailable.");
            int limit = gpu.Context.MaxTextureSize;
            if (sourceWidth > limit || sourceHeight > limit || info.Width > gpu.Context.MaxRenderTargetSize || info.Height > gpu.Context.MaxRenderTargetSize)
            { Outcome = PreviewAccelerationOutcome.CpuSizeLimit; return false; }
            using var surface = SKSurface.Create(gpu.Context, false, info) ?? throw new InvalidOperationException("GPU target unavailable.");
            surface.Canvas.Clear(SKColors.White); draw(surface.Canvas); surface.Canvas.Flush();
            if (!surface.ReadPixels(info, target, checked(info.Width * 4), 0, 0) || gpu.Context.IsAbandoned)
                throw new InvalidOperationException("GPU readback unavailable.");
            Outcome = PreviewAccelerationOutcome.Gpu; return true;
        }
        catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException))
        { Disable(PreviewAccelerationOutcome.CpuDeviceFailure); return false; }
    }

    /// <summary>Проверяет рисование, формат, начало координат и фактическую передачу пикселей, а не только перечисление адаптеров.</summary>
    private bool EnsureContext()
    {
        if (disabled) { Outcome = attempted ? PreviewAccelerationOutcome.CpuDeviceFailure : PreviewAccelerationOutcome.CpuDisabled; return false; }
        if (attempted) { if (gpu is null) Outcome = PreviewAccelerationOutcome.CpuUnavailable; return gpu is not null; }
        attempted = true;
        try
        {
            gpu = factory();
            if (gpu is null || !gpu.MakeCurrent()) { Disable(PreviewAccelerationOutcome.CpuUnavailable); return false; }
            gpu.Context.SetResourceCacheLimit(32 * 1024 * 1024);
            var info = new SKImageInfo(2, 2, SKColorType.Bgra8888, SKAlphaType.Opaque);
            using var target = SKSurface.Create(gpu.Context, false, info) ?? throw new InvalidOperationException("GPU probe target unavailable.");
            target.Canvas.Clear(SKColors.White);
            using var paint = new SKPaint { Color = new SKColor(17, 61, 193), IsAntialias = false };
            target.Canvas.DrawRect(0, 0, 1, 1, paint);
            using var sample = new SKBitmap(info);
            if (!target.ReadPixels(info, sample.GetPixels(), sample.RowBytes, 0, 0) || gpu.Context.IsAbandoned ||
                sample.GetPixel(0, 0) != paint.Color || sample.GetPixel(1, 1) != SKColors.White)
                throw new InvalidOperationException("GPU probe pixels disagree.");
            return true;
        }
        catch (Exception error) when (error is not (OperationCanceledException or OutOfMemoryException))
        { Disable(PreviewAccelerationOutcome.CpuUnavailable); return false; }
    }

    /// <inheritdoc/>
    public bool TryTransform(byte[] source, int width, int height, int orientation, int quarterTurns,
        bool flipX, bool flipY, out byte[]? output)
    {
        Verify(); output = null;
        if (width is < 1 or > PageProtocol.MaxDimension || height is < 1 or > PageProtocol.MaxDimension ||
            (long)width * height > PageProtocol.MaxPixels || source.Length != (long)width * height * 4 ||
            orientation is < 1 or > 8 || quarterTurns is < 0 or > 3) throw new ArgumentException("Invalid preview transform.");
        if (!EnsureContext()) return false;
        bool swap = (orientation >= 5) ^ (quarterTurns % 2 != 0);
        int ow = swap ? height : width, oh = swap ? width : height;
        var candidate = new byte[source.Length]; var inputPin = GCHandle.Alloc(source, GCHandleType.Pinned);
        try
        {
            var targetPin = GCHandle.Alloc(candidate, GCHandleType.Pinned);
            try
            {
                using var pixmap = new SKPixmap(new(width, height, SKColorType.Bgra8888, SKAlphaType.Opaque), inputPin.AddrOfPinnedObject(), width * 4);
                using var image = SKImage.FromPixels(pixmap) ?? throw new NotSupportedException("Preview source unavailable.");
                (float X, float Y) Map(float x, float y)
                {
                    (x, y) = orientation switch
                    {
                        2 => (width - x, y),
                        3 => (width - x, height - y),
                        4 => (x, height - y),
                        5 => (y, x),
                        6 => (height - y, x),
                        7 => (height - y, width - x),
                        8 => (y, width - x),
                        _ => (x, y)
                    };
                    int w = orientation >= 5 ? height : width, h = orientation >= 5 ? width : height;
                    if (flipX) x = w - x; if (flipY) y = h - y;
                    return quarterTurns switch { 1 => (h - y, x), 2 => (w - x, h - y), 3 => (y, w - x), _ => (x, y) };
                }
                var o = Map(0, 0); var x = Map(1, 0); var y = Map(0, 1);
                bool success = TryDraw(new(ow, oh, SKColorType.Bgra8888, SKAlphaType.Opaque), targetPin.AddrOfPinnedObject(), width, height, canvas =>
                {
                    canvas.SetMatrix(new(x.X - o.X, y.X - o.X, o.X, x.Y - o.Y, y.Y - o.Y, o.Y, 0, 0, 1));
                    canvas.DrawImage(image, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
                });
                if (success) output = candidate;
                return success;
            }
            finally { targetPin.Free(); }
        }
        finally { inputPin.Free(); }
    }

    private void Disable(PreviewAccelerationOutcome reason)
    {
        Outcome = reason;
        // Инициализация предпринимается один раз; ошибка устройства также предотвращает повторные вызовы драйвера для каждого кадра.
        if (reason == PreviewAccelerationOutcome.CpuDeviceFailure) disabled = true;
        var old = gpu; gpu = null;
        try { old?.Dispose(); } catch { /* Завершение рабочего процесса остаётся границей собственных ресурсов. */ }
    }
    private void Verify()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (thread != Environment.CurrentManagedThreadId) throw new InvalidOperationException("GPU renderer thread mismatch.");
    }
    /// <summary>Освобождает контекст после всех заимствованных буферов и поверхностей в потоке владельца рабочего процесса.</summary>
    public void Dispose() { if (disposed) return; Verify(); Disable(Outcome); disposed = true; }
}
