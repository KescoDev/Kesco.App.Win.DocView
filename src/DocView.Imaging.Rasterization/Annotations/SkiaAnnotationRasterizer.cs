using System.Runtime.InteropServices;
using DocView.Imaging.Contracts;
using SkiaSharp;

namespace DocView.Imaging.Rasterization;

/// <summary>Переносимая композиция аннотаций только рабочего процесса с рисованием прямо в исключительный кадр ограниченного размера.</summary>
/// <remarks>Source-space layers are clipped and transformed without a full-size mark bitmap. All native
/// surfaces/paints/pins die before return. Caller discards partial pixels on failure. No UI, filesystem,
/// author lookup or persistence is performed; cancellation/native deadlines belong to the worker owner.</remarks>
public sealed class SkiaAnnotationRasterizer : IAnnotationRasterizer
{
    /// <inheritdoc />
    public void Draw(PageFrame frame, AnnotationRasterViewport viewport, IEnumerable<AnnotationRasterLayer> layers, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(frame); ArgumentNullException.ThrowIfNull(viewport); ArgumentNullException.ThrowIfNull(layers);
        viewport.Transform.Validate(); ValidateBounds(viewport.VisibleBounds);
        if (frame.Width is < 1 or > PageProtocol.MaxDimension || frame.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)frame.Width * frame.Height > PageProtocol.MaxPixels || frame.Pixels.LongLength != (long)frame.Width * frame.Height * 4)
            throw new ArgumentException("Invalid private annotation frame.");
        // По договору PageFrame содержит непрозрачный BGRA. Не трактуем обычный альфа-канал как пиксели с предварительным умножением.
        for (int offset = 3; offset < frame.Pixels.Length; offset += 4)
            if (frame.Pixels[offset] != 255) throw new ArgumentException("Annotation base frame must be opaque.");
        token.ThrowIfCancellationRequested(); var pin = GCHandle.Alloc(frame.Pixels, GCHandleType.Pinned);
        try
        {
            using var surface = SKSurface.Create(new SKImageInfo(frame.Width, frame.Height, SKColorType.Bgra8888, SKAlphaType.Opaque),
                pin.AddrOfPinnedObject(), checked(frame.Width * 4)) ?? throw new NotSupportedException("Annotation surface unavailable.");
            var canvas = surface.Canvas; var textBudget = new AnnotationTextLayout.WorkBudget(); int count = 0;
            foreach (var layer in layers)
            {
                token.ThrowIfCancellationRequested();
                if (++count > AnnotationInspectionProtocol.MaximumMarks) throw new NotSupportedException("Annotation layer budget exceeded.");
                Validate(layer);
                if (!Intersects(layer.Bounds, viewport.VisibleBounds)) continue;
                DrawLayer(canvas, layer, viewport, textBudget, token);
            }
            canvas.Flush(); token.ThrowIfCancellationRequested();
        }
        finally { pin.Free(); }
    }

    /// <summary>Однократно объединяет поворот отметки с видимой областью страницы, ограничивая обрезку, преобразования текста и заимствование изображения одним слоем.</summary>
    internal static void DrawLayer(SKCanvas canvas, AnnotationRasterLayer layer, AnnotationRasterViewport viewport,
        AnnotationTextLayout.WorkBudget textBudget, CancellationToken token, bool requireEditableEmbedding = false)
    {
        bool transpose = (layer.Rotation - 1) % 2 != 0;
        float width = (float)(transpose ? layer.Bounds.Height : layer.Bounds.Width), height = (float)(transpose ? layer.Bounds.Width : layer.Bounds.Height);
        int saved = canvas.Save();
        try
        {
            var matrix = LocalToDevice(layer, viewport.Transform, width, height); canvas.SetMatrix(matrix);
            var rectangle = new SKRect(0, 0, width, height); canvas.ClipRect(rectangle);
            using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(layer.Style.PrimaryColor), Style = SKPaintStyle.Fill };
            if (layer.Kind is 6 or 10) canvas.DrawRect(rectangle, paint);
            if (layer.Kind is 5 or 10)
            {
                paint.Style = SKPaintStyle.Stroke; paint.StrokeWidth = (float)layer.Style.LineWidth;
                if (layer.Kind == 10) paint.Color = SKColors.Black;
                canvas.DrawRect(rectangle, paint);
            }
            if (layer.Kind is 7 or 10) AnnotationTextLayout.Draw(canvas, layer, viewport, width, height, textBudget, token, requireEditableEmbedding);
            if (layer.Image is { } image) DrawImage(canvas, image, rectangle);
        }
        finally { canvas.RestoreToCount(saved); }
    }

    /// <summary>Заимствует декодированный DIB отправителя; ссылки изображения и закреплённая память не переживают синхронное рисование.</summary>
    private static void DrawImage(SKCanvas canvas, AnnotationRasterImage image, SKRect rectangle)
    {
        var pin = GCHandle.Alloc(image.Pixels, GCHandleType.Pinned);
        try
        {
            using var pixmap = new SKPixmap(new SKImageInfo(image.Width, image.Height, SKColorType.Bgra8888, SKAlphaType.Unpremul),
                pin.AddrOfPinnedObject(), checked(image.Width * 4));
            using var native = SKImage.FromPixels(pixmap) ?? throw new NotSupportedException("Embedded annotation image unavailable.");
            canvas.DrawImage(native, rectangle, new SKSamplingOptions(SKFilterMode.Linear));
        }
        finally { pin.Free(); }
    }

    /// <summary>Преобразует неповёрнутые локальные исходные края через RotateFlipType+1 отметки, затем через зафиксированное преобразование страницы в отображение.</summary>
    private static SKMatrix LocalToDevice(AnnotationRasterLayer layer, AnnotationRasterTransform viewport, float width, float height)
    {
        (double X, double Y) Map(double x, double y)
        {
            (x, y) = ((layer.Rotation - 1) & 3) switch
            { 1 => (height - y, x), 2 => (width - x, height - y), 3 => (y, width - x), _ => (x, y) };
            if (layer.Rotation > 4) x = layer.Bounds.Width - x;
            return viewport.Map(layer.Bounds.X + x, layer.Bounds.Y + y);
        }
        var origin = Map(0, 0); var xAxis = Map(1, 0); var yAxis = Map(0, 1);
        static float Finite(double value) => double.IsFinite(value) && Math.Abs(value) <= 10_000_000 ? (float)value :
            throw new NotSupportedException("Annotation device geometry exceeds supported bounds.");
        return new SKMatrix(Finite(xAxis.X - origin.X), Finite(yAxis.X - origin.X), Finite(origin.X),
            Finite(xAxis.Y - origin.Y), Finite(yAxis.Y - origin.Y), Finite(origin.Y), 0, 0, 1);
    }

    private static bool Intersects(NativeAnnotationBounds a, NativeAnnotationBounds b) =>
        a.X < b.X + b.Width && a.X + a.Width > b.X && a.Y < b.Y + b.Height && a.Y + a.Height > b.Y;
    private static void ValidateBounds(NativeAnnotationBounds value)
    {
        if (!double.IsFinite(value.X) || !double.IsFinite(value.Y) || !double.IsFinite(value.Width) || !double.IsFinite(value.Height) ||
            !double.IsFinite(value.X + value.Width) || !double.IsFinite(value.Y + value.Height) || value.Width <= 0 || value.Height <= 0)
            throw new NotSupportedException("Invalid annotation draw bounds.");
    }
    /// <summary>Отклоняет неверный системный ввод и превышение лимита до выделения памяти; текст и пути не попадают в сообщения исключений.</summary>
    private static void Validate(AnnotationRasterLayer layer)
    {
        ArgumentNullException.ThrowIfNull(layer); ValidateBounds(layer.Bounds);
        if (layer.Kind is not (0 or 1 or 2 or 5 or 6 or 7 or 10) || layer.Rotation is < 1 or > 8 ||
            layer.Bounds.Width > 10_000_000 || layer.Bounds.Height > 10_000_000 ||
            !double.IsFinite(layer.Style.LineWidth) || layer.Style.LineWidth is < 0 or > 1_000_000 ||
            layer.Text?.Length > AnnotationInspectionProtocol.MaximumTextCharacters)
            throw new NotSupportedException("Unsupported annotation draw primitive.");
        if (layer.Image is { } image && (image.Width is < 1 or > PageProtocol.MaxDimension || image.Height is < 1 or > PageProtocol.MaxDimension ||
            (long)image.Width * image.Height > PageProtocol.MaxPixels || image.Pixels.LongLength != (long)image.Width * image.Height * 4))
            throw new NotSupportedException("Embedded annotation exceeds pixel budget.");
    }
}
