namespace DocView.Imaging.Contracts;

/// <summary>Чистая замена прежней подготовки координат SetRawStamps, GetStampRectangleOnOriginal и DrawStamps.</summary>
/// <remarks>Preserves source pixel/DPI units, integer physical rectangle truncation and integer rotation center.
/// No GDI, mutable page rotation, bitmap clone, viewport guess or DB mutation. Used by the isolated overlay
/// producer and portable pointer placement before composing the current page-to-preview/output transform.
/// Native/image ownership and permission checks stay outside.</remarks>
public static class StampGeometry
{
    /// <summary>Восстанавливает прежнюю растровую сетку PDF, включая сниженное DPI страниц длиннее 24 дюймов.</summary>
    /// <remarks>ImageModel.TryReadPdf receives SizeF extents, truncates scaled 200 DPI, then PageModel truncates
    /// pixel extents. Preserve that order independently of the preview's resolution. Extreme extents yielding
    /// zero DPI/dimensions are unsupported for stamps, not a request for a guessed replacement resolution.</remarks>
    public static StampPageSpace PdfPageSpace(double widthPoints, double heightPoints)
    {
        float width = (float)widthPoints, height = (float)heightPoints;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width <= 0 || height <= 0)
            throw new NotSupportedException("Unsupported stamp page dimensions.");
        float longest = Math.Max(width, height);
        int dpi = (int)(200 * (longest <= 1728 ? 1 : 1728 / longest));
        if (dpi <= 0) throw new NotSupportedException("Unsupported stamp page density.");
        return new(Dimension(width * (double)dpi / 72), Dimension(height * (double)dpi / 72), dpi, dpi);
    }

    /// <summary>Сопоставляет края неповёрнутого декодированного битмапа краям исходной страницы, сохраняя произвольный серверный угол штампа.</summary>
    public static AnnotationRasterTransform BitmapToPage(StampPageSpace page, StampBitmap bitmap, StampPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(page); ArgumentNullException.ThrowIfNull(bitmap); ArgumentNullException.ThrowIfNull(placement);
        if (page.Width <= 0 || page.Height <= 0 || !Density(page.DpiX) || !Density(page.DpiY) ||
            !Density(bitmap.DpiX) || !Density(bitmap.DpiY) || bitmap.Image is not { Width: > 0, Height: > 0 } image ||
            placement.SavedPageRotation is not (0 or 90 or 180 or 270)) throw new NotSupportedException("Unsupported stamp geometry.");
        int turns = placement.SavedPageRotation / 90;
        var (width, height) = PhysicalSize(page, bitmap, turns);
        double x = placement.X, y = placement.Y;
        // Отменяем сохранённый поворот страницы перед исправлением соответствия исходного угла отображавшемуся верхнему левому.
        (x, y) = turns switch
        {
            1 => (y, page.Height - x - height),
            2 => (page.Width - x - width, page.Height - y - height),
            3 => (page.Width - y - width, x),
            _ => (x, y)
        };
        double centerX = width / 2, centerY = height / 2;
        double radians = (placement.StampRotation % 360) * Math.PI / 180;
        double cosine = Math.Cos(radians), sine = Math.Sin(radians);
        (double X, double Y) Map(double bitmapX, double bitmapY)
        {
            double u = bitmapX / image.Width, v = bitmapY / image.Height;
            (u, v) = turns switch { 1 => (v, 1 - u), 2 => (1 - u, 1 - v), 3 => (1 - v, u), _ => (u, v) };
            double localX = u * width - centerX, localY = v * height - centerY;
            return (x + centerX + localX * cosine - localY * sine, y + centerY + localX * sine + localY * cosine);
        }
        var origin = Map(0, 0); var right = Map(image.Width, 0); var bottom = Map(0, image.Height);
        var result = new AnnotationRasterTransform((right.X - origin.X) / image.Width, (right.Y - origin.Y) / image.Width,
            (bottom.X - origin.X) / image.Height, (bottom.Y - origin.Y) / image.Height, origin.X, origin.Y);
        result.Validate(); return result;
    }

    /// <summary>Преобразует указатель текущего кадра в начальное размещение штампа на чистой полной исходной странице.</summary>
    /// <remarks>View must subtract image layout offsets/scale into frame pixels first. This uses the exact render map,
    /// not monitor DPI. It preserves legacy top-left clamping, including partial edge overhang and signed stored
    /// coordinates. QuarterTurns is the displayed orientation; the caller must resolve its relation to persisted
    /// rotation before any write. No physical crop/flip, source authority or save receipt is inferred.</remarks>
    public static StampPlacement PlaceAtFramePoint(StampPageView view, StampBitmap bitmap, double frameX, double frameY)
    {
        ArgumentNullException.ThrowIfNull(view); ArgumentNullException.ThrowIfNull(bitmap); view.Validate();
        if (!double.IsFinite(frameX) || !double.IsFinite(frameY)) throw new ArgumentException("Invalid stamp pointer.");
        var map = view.PageToFrame;
        double determinant = map.XX * map.YY - map.XY * map.YX;
        double dx = frameX - map.X, dy = frameY - map.Y;
        double sourceX = (map.YY * dx - map.YX * dy) / determinant;
        double sourceY = (map.XX * dy - map.XY * dx) / determinant;
        if (!double.IsFinite(sourceX) || !double.IsFinite(sourceY) || sourceX < int.MinValue || sourceX > int.MaxValue ||
            sourceY < int.MinValue || sourceY > int.MaxValue) throw new ArgumentException("Stamp pointer exceeds source coordinates.");
        var (width, height) = PhysicalSize(view.Page, bitmap, view.QuarterTurns);
        // Промежуточные значения long предотвращают переполнение до прежнего ограничения углов при далёком положении указателя вне страницы.
        long x = (int)sourceX, y = (int)sourceY;
        if (view.QuarterTurns is 2 or 3) x -= width;
        if (view.QuarterTurns is 1 or 2) y -= height;
        x = Math.Clamp(x, 0, view.Page.Width - 1L); y = Math.Clamp(y, 0, view.Page.Height - 1L);
        (x, y) = view.QuarterTurns switch
        {
            1 => (view.Page.Height - y - height, x),
            2 => (view.Page.Width - x - width, view.Page.Height - y - height),
            3 => (y, view.Page.Width - x - width),
            _ => (x, y)
        };
        return new(checked((int)x), checked((int)y), view.QuarterTurns * 90, 0);
    }

    /// <summary>Воспроизводит арифметику DPI типа float в Bitmap до умножения на DPI страницы типа double в PageModel.</summary>
    private static (int Width, int Height) PhysicalSize(StampPageSpace page, StampBitmap bitmap, int turns)
    {
        if (bitmap.Image is not { Width: > 0, Height: > 0 } image || !Density((float)bitmap.DpiX) ||
            !Density((float)bitmap.DpiY) || !Density(page.DpiX) || !Density(page.DpiY))
            throw new NotSupportedException("Unsupported stamp density.");
        float inchWidth = image.Width / (float)bitmap.DpiX, inchHeight = image.Height / (float)bitmap.DpiY;
        return (Dimension((turns % 2 == 0 ? inchWidth : inchHeight) * page.DpiX),
            Dimension((turns % 2 == 0 ? inchHeight : inchWidth) * page.DpiY));
    }

    private static bool Density(double value) => double.IsFinite(value) && value > 0;
    /// <summary>Прежнее построение прямоугольника отбрасывает дробную часть положительных физических размеров до целых исходных пикселей.</summary>
    private static int Dimension(double value) => double.IsFinite(value) && value >= 1 && value <= int.MaxValue
        ? (int)value : throw new NotSupportedException("Unsupported stamp rectangle dimensions.");
}
