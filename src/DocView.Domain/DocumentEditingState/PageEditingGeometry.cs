namespace DocView.Domain;

/// <summary>Исходные координаты, независимые от разрешения просмотра: растровые пиксели или пункты PDF.</summary>
public enum EditingCoordinateSpace
{
    /// <summary>Координаты пикселей TIFF и изображений с отдельно записанной горизонтальной и вертикальной плотностью.</summary>
    Pixels,
    /// <summary>Координаты страницы PDF: 72 пункта на дюйм, а не выбранное DPI отрисовки.</summary>
    PdfPoints
}

/// <summary>Конечная точка исходной страницы для редактора и адаптеров без типов WPF и рисования.</summary>
public readonly record struct EditingPoint(double X, double Y);

/// <summary>Исходный прямоугольник; пустое выделение допустимо, но проверка сохраняемой обрезки его отклоняет.</summary>
public readonly record struct EditingRectangle(double X, double Y, double Width, double Height)
{
    /// <summary>Дальний горизонтальный край в тех же исходных координатах.</summary>
    public double Right => X + Width;
    /// <summary>Дальний вертикальный край в тех же исходных координатах.</summary>
    public double Bottom => Y + Height;
    /// <summary>Признак возможности представить конечное выделение, включая пустое пересечение.</summary>
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) &&
        double.IsFinite(Height) && double.IsFinite(Right) && double.IsFinite(Bottom) && Width >= 0 && Height >= 0;
    /// <summary>Ограничивает перетаскивание любого направления без округления исходных координат PDF.</summary>
    public static EditingRectangle Between(EditingPoint first, EditingPoint second) =>
        new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
    /// <summary>Обрезает только временное выделение; команды обрезки отдельно отклоняют неверные и пустые значения.</summary>
    public EditingRectangle Intersect(EditingRectangle other)
    {
        if (!IsFinite || !other.IsFinite) throw new ArgumentException("Selection bounds must be finite.");
        double left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        return new(left, top, Math.Max(0, Math.Min(Right, other.Right) - left), Math.Max(0, Math.Min(Bottom, other.Bottom) - top));
    }
}

/// <summary>Неизменные размеры и плотность исходной страницы для проверки обрезки, физического размера и контрактов записи.</summary>
/// <remarks>TIFF preserves separate DPI axes; absent/unitless source density stays unknown, never guessed.
/// PDF dimensions stay in points and density is 72 on both axes.
/// Default struct values are invalid and must pass Validate before entering an editing graph.</remarks>
public readonly record struct EditingPageGeometry(double Width, double Height, double? DpiX, double? DpiY,
    EditingCoordinateSpace Space)
{
    /// <summary>Неизменные исходные границы; отмена обрезки восстанавливает точно этот прямоугольник.</summary>
    public EditingRectangle Bounds => new(0, 0, Width, Height);
    /// <summary>Отклоняет неполные метаданные проверки до принятия редактором любой операции.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Space) || !double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 ||
            DpiX is { } dpiX && (!double.IsFinite(dpiX) || dpiX <= 0) ||
            DpiY is { } dpiY && (!double.IsFinite(dpiY) || dpiY <= 0) ||
            Space == EditingCoordinateSpace.PdfPoints && (DpiX != 72 || DpiY != 72) ||
            Space == EditingCoordinateSpace.Pixels && (Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid native page geometry.");
    }
    /// <summary>Проверяет положительные полные границы; в отличие от прежней реализации Right и Bottom не выходят за страницу.</summary>
    /// <remarks>Raster crop is integral in source pixels; PDF crop preserves fractional point precision.</remarks>
    public bool AllowsCrop(EditingRectangle crop)
    {
        Validate();
        return crop.IsFinite && crop.Width > 0 && crop.Height > 0 && crop.X >= 0 && crop.Y >= 0 &&
            crop.Right <= Width && crop.Bottom <= Height && (Space != EditingCoordinateSpace.Pixels ||
                crop.X == Math.Truncate(crop.X) && crop.Y == Math.Truncate(crop.Y) &&
                crop.Width == Math.Truncate(crop.Width) && crop.Height == Math.Truncate(crop.Height));
    }
}

/// <summary>Преобразование физической правки: отражения исходных осей, затем четверти оборота по часовой стрелке, как в PageModel.</summary>
/// <remarks>Crop remains in source coordinates. These methods translate editor selection/overlays, never
/// decode or modify a bitmap. Presentation applies its viewport DIP/scroll mapping before calling ToSource.</remarks>
public readonly record struct EditingPageTransform(int QuarterTurns, bool FlipX = false, bool FlipY = false)
{
    /// <summary>Отклоняет неверную ориентацию до изменения графа и результата.</summary>
    public void Validate()
    { if (QuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(QuarterTurns)); }
    /// <summary>Добавляет один поворот по часовой стрелке или против неё без изменения признаков отражения исходных осей.</summary>
    public EditingPageTransform Rotate(int quarterTurns)
    { Validate(); return this with { QuarterTurns = (int)(((long)QuarterTurns + quarterTurns) % 4 + 4) % 4 }; }
    /// <summary>Преобразует исходные координаты в обрезанную ориентированную страницу до масштабирования видимой области.</summary>
    public EditingPoint ToDisplay(EditingPoint source, EditingRectangle crop)
    {
        ValidatePoint(source, crop); double x = source.X - crop.X, y = source.Y - crop.Y;
        if (FlipX) x = crop.Width - x; if (FlipY) y = crop.Height - y;
        return QuarterTurns switch
        {
            0 => new(x, y),
            1 => new(crop.Height - y, x),
            2 => new(crop.Width - x, crop.Height - y),
            _ => new(y, crop.Width - x)
        };
    }
    /// <summary>Обращает физическое преобразование ровно один раз, восстанавливая смещения обрезки в исходных координатах.</summary>
    public EditingPoint ToSource(EditingPoint display, EditingRectangle crop)
    {
        ValidatePoint(display, crop);
        var original = QuarterTurns switch
        {
            0 => display,
            1 => new EditingPoint(display.Y, crop.Height - display.X),
            2 => new EditingPoint(crop.Width - display.X, crop.Height - display.Y),
            _ => new EditingPoint(crop.Width - display.Y, display.X)
        };
        double x = FlipX ? crop.Width - original.X : original.X, y = FlipY ? crop.Height - original.Y : original.Y;
        return new(x + crop.X, y + crop.Y);
    }
    /// <summary>Переводит временный отображаемый прямоугольник обратно в исходные координаты без неявной обрезки и округления.</summary>
    public EditingRectangle SelectionToSource(EditingRectangle selection, EditingRectangle crop)
    {
        if (!selection.IsFinite) throw new ArgumentException("Selection must be finite.", nameof(selection));
        return EditingRectangle.Between(ToSource(new(selection.X, selection.Y), crop), ToSource(new(selection.Right, selection.Bottom), crop));
    }
    /// <summary>Возвращает исходные выходные ширину, высоту и плотность; нечётный поворот меняет местами обе физические оси.</summary>
    public EditingPageGeometry OutputGeometry(EditingPageGeometry source, EditingRectangle crop)
    {
        Validate(); if (!source.AllowsCrop(crop)) throw new ArgumentException("Crop lies outside source bounds.", nameof(crop));
        return QuarterTurns % 2 == 0 ? source with { Width = crop.Width, Height = crop.Height } :
            new(crop.Height, crop.Width, source.DpiY, source.DpiX, source.Space);
    }
    /// <summary>Общая проверка конечных координат; аннотации вне страницы остаются представимыми до явной обрезки.</summary>
    private void ValidatePoint(EditingPoint point, EditingRectangle crop)
    {
        Validate(); if (!crop.IsFinite || crop.Width <= 0 || crop.Height <= 0 || !double.IsFinite(point.X) || !double.IsFinite(point.Y))
            throw new ArgumentException("Transform coordinates must be finite and crop must be positive.");
    }
}
