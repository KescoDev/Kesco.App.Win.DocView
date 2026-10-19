namespace DocView.Domain;

/// <summary>Вычисленный прямоугольник изображения внутри физического листа в единицах 1/96 дюйма.</summary>
public sealed record PrintPageLayout(double X, double Y, double Width, double Height,
    double ClipX, double ClipY, double ClipWidth, double ClipHeight)
{
    /// <summary>Вписывает или обрезает точную физическую страницу с учётом пользовательских и аппаратных полей, не искажая пропорции.</summary>
    public static PrintPageLayout Calculate(PrintScale scale, PrintMargins margins, double imageWidthMm, double imageHeightMm,
        double paperWidth, double paperHeight, double hardLeft, double hardTop, double printableWidth, double printableHeight)
    {
        double[] values = [imageWidthMm, imageHeightMm, paperWidth, paperHeight, hardLeft, hardTop, printableWidth, printableHeight];
        if (!Enum.IsDefined(scale) || margins is null || !margins.IsValid() || values.Any(x => !double.IsFinite(x)) ||
            imageWidthMm <= 0 || imageHeightMm <= 0 || paperWidth <= 0 || paperHeight <= 0 ||
            hardLeft < 0 || hardTop < 0 || printableWidth <= 0 || printableHeight <= 0)
            throw new ArgumentException("Invalid print geometry.");
        const double unitsPerMm = 96 / 25.4;
        double left = Math.Max(hardLeft, margins.Left * unitsPerMm), top = Math.Max(hardTop, margins.Top * unitsPerMm);
        double right = Math.Min(hardLeft + printableWidth, paperWidth - margins.Right * unitsPerMm);
        double bottom = Math.Min(hardTop + printableHeight, paperHeight - margins.Bottom * unitsPerMm);
        double width = right - left, height = bottom - top;
        if (width <= 0 || height <= 0) throw new ArgumentException("Print margins leave no imageable area.");
        double imageWidth = imageWidthMm * unitsPerMm, imageHeight = imageHeightMm * unitsPerMm;
        double factor = scale == PrintScale.Fit ? Math.Min(width / imageWidth, height / imageHeight) : 1;
        imageWidth *= factor; imageHeight *= factor;
        return new(left, top, imageWidth, imageHeight, left, top, width, height);
    }
}
