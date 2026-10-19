using DocView.Application;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Infrastructure;

/// <summary>Переносимый ограниченный просмотр листа с точным уравнением компоновки и обрезки системного средства записи XPS.</summary>
/// <remarks>Caller supplies an actual already cropped/transformed/annotated page from the same captured request.
/// The preview is not a print source: output preparation still renders at the driver DPI under independent Print rights.</remarks>
public static class RasterPrintPreview
{
    /// <summary>Создаёт непрозрачный кадр листа BGRA; вызывающая сторона планирует CPU-работу через существующего ограниченного владельца отрисовки.</summary>
    public static PageFrame Create(PrintRequest request, PrintSurface surface, PrintRasterPage page,
        CancellationToken token, int maxEdge = 1600)
    {
        if (!request.IsValid() || !surface.IsValid() || maxEdge is < 64 or > 2200 || page.Frame.Width <= 0 || page.Frame.Height <= 0 ||
            page.Frame.Pixels.LongLength != (long)page.Frame.Width * page.Frame.Height * 4)
            throw new DeliveryRefusalException(DeliveryIssue.Invalid);
        var layout = PrintPageLayout.Calculate(request.Scale, request.Margins, page.WidthMillimetres, page.HeightMillimetres,
            surface.Width, surface.Height, surface.Left, surface.Top, surface.PrintableWidth, surface.PrintableHeight);
        double factor = maxEdge / Math.Max(surface.Width, surface.Height);
        int width = Math.Max(1, (int)Math.Ceiling(surface.Width * factor)), height = Math.Max(1, (int)Math.Ceiling(surface.Height * factor));
        byte[] pixels = new byte[checked(width * height * 4)]; Array.Fill(pixels, (byte)255);
        for (int y = 0; y < height; y++)
        {
            token.ThrowIfCancellationRequested(); double sheetY = (y + .5) / factor;
            if (sheetY < layout.ClipY || sheetY >= layout.ClipY + layout.ClipHeight || sheetY < layout.Y || sheetY >= layout.Y + layout.Height) continue;
            int sourceY = Math.Clamp((int)((sheetY - layout.Y) / layout.Height * page.Frame.Height), 0, page.Frame.Height - 1);
            for (int x = 0; x < width; x++)
            {
                double sheetX = (x + .5) / factor;
                if (sheetX < layout.ClipX || sheetX >= layout.ClipX + layout.ClipWidth || sheetX < layout.X || sheetX >= layout.X + layout.Width) continue;
                int sourceX = Math.Clamp((int)((sheetX - layout.X) / layout.Width * page.Frame.Width), 0, page.Frame.Width - 1);
                int source = (sourceY * page.Frame.Width + sourceX) * 4, destination = (y * width + x) * 4;
                page.Frame.Pixels.AsSpan(source, 4).CopyTo(pixels.AsSpan(destination, 4));
            }
        }
        return new(1, width, height, pixels, 0);
    }
}
