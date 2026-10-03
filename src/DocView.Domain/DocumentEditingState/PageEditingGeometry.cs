namespace DocView.Domain;

/// <summary>Native coordinates retained independently of preview resolution: raster pixels or PDF points.</summary>
public enum EditingCoordinateSpace
{
    /// <summary>TIFF/image pixel coordinates with independently recorded horizontal and vertical density.</summary>
    Pixels,
    /// <summary>PDF page coordinates, using 72 points per inch rather than a chosen rendering DPI.</summary>
    PdfPoints
}

/// <summary>Finite native page point used by the editor and adapters, without WPF or drawing types.</summary>
public readonly record struct EditingPoint(double X, double Y);

/// <summary>Native rectangle; an empty selection is allowed, but persistent crop validation rejects it.</summary>
public readonly record struct EditingRectangle(double X, double Y, double Width, double Height)
{
    /// <summary>Far horizontal edge in the same native coordinate space.</summary>
    public double Right => X + Width;
    /// <summary>Far vertical edge in the same native coordinate space.</summary>
    public double Bottom => Y + Height;
    /// <summary>Whether the rectangle can represent a finite selection, including an empty intersection.</summary>
    public bool IsFinite => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Width) &&
        double.IsFinite(Height) && double.IsFinite(Right) && double.IsFinite(Bottom) && Width >= 0 && Height >= 0;
    /// <summary>Bounds a drag in either direction, without rounding native PDF coordinates.</summary>
    public static EditingRectangle Between(EditingPoint first, EditingPoint second) =>
        new(Math.Min(first.X, second.X), Math.Min(first.Y, second.Y), Math.Abs(first.X - second.X), Math.Abs(first.Y - second.Y));
    /// <summary>Clips only transient selection; crop commands separately reject invalid or empty values.</summary>
    public EditingRectangle Intersect(EditingRectangle other)
    {
        if (!IsFinite || !other.IsFinite) throw new ArgumentException("Selection bounds must be finite.");
        double left = Math.Max(X, other.X), top = Math.Max(Y, other.Y);
        return new(left, top, Math.Max(0, Math.Min(Right, other.Right) - left), Math.Max(0, Math.Min(Bottom, other.Bottom) - top));
    }
}

/// <summary>Immutable source page extent/density; used by crop validation, physical sizing and writer contracts.</summary>
/// <remarks>TIFF preserves separate DPI axes; absent/unitless source density stays unknown, never guessed.
/// PDF dimensions stay in points and density is 72 on both axes.
/// Default struct values are invalid and must pass Validate before entering an editing graph.</remarks>
public readonly record struct EditingPageGeometry(double Width, double Height, double? DpiX, double? DpiY,
    EditingCoordinateSpace Space)
{
    /// <summary>Unmodified source extent; uncrop restores precisely this rectangle.</summary>
    public EditingRectangle Bounds => new(0, 0, Width, Height);
    /// <summary>Rejects incomplete inspection metadata before an editor can accept any operation.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Space) || !double.IsFinite(Width) || !double.IsFinite(Height) || Width <= 0 || Height <= 0 ||
            DpiX is { } dpiX && (!double.IsFinite(dpiX) || dpiX <= 0) ||
            DpiY is { } dpiY && (!double.IsFinite(dpiY) || dpiY <= 0) ||
            Space == EditingCoordinateSpace.PdfPoints && (DpiX != 72 || DpiY != 72) ||
            Space == EditingCoordinateSpace.Pixels && (Width != Math.Truncate(Width) || Height != Math.Truncate(Height)))
            throw new ArgumentException("Invalid native page geometry.");
    }
    /// <summary>Validates positive full bounds; unlike legacy, Right/Bottom cannot escape the page.</summary>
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

/// <summary>Physical edit transform: flips of original axes followed by clockwise quarter turns, matching PageModel.</summary>
/// <remarks>Crop remains in source coordinates. These methods translate editor selection/overlays, never
/// decode or modify a bitmap. Presentation applies its viewport DIP/scroll mapping before calling ToSource.</remarks>
public readonly record struct EditingPageTransform(int QuarterTurns, bool FlipX = false, bool FlipY = false)
{
    /// <summary>Rejects invalid orientation before any graph or output mutation.</summary>
    public void Validate()
    { if (QuarterTurns is < 0 or > 3) throw new ArgumentOutOfRangeException(nameof(QuarterTurns)); }
    /// <summary>Composes one clockwise/counterclockwise edit without affecting original-axis flip flags.</summary>
    public EditingPageTransform Rotate(int quarterTurns)
    { Validate(); return this with { QuarterTurns = (int)(((long)QuarterTurns + quarterTurns) % 4 + 4) % 4 }; }
    /// <summary>Maps original native coordinates to the cropped, oriented page before viewport scaling.</summary>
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
    /// <summary>Reverses the physical transform exactly once, restoring source-space crop offsets.</summary>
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
    /// <summary>Converts a transient displayed rectangle back to source space, without implicit clipping or rounding.</summary>
    public EditingRectangle SelectionToSource(EditingRectangle selection, EditingRectangle crop)
    {
        if (!selection.IsFinite) throw new ArgumentException("Selection must be finite.", nameof(selection));
        return EditingRectangle.Between(ToSource(new(selection.X, selection.Y), crop), ToSource(new(selection.Right, selection.Bottom), crop));
    }
    /// <summary>Returns output native width/height and density; odd rotations exchange both physical axes.</summary>
    public EditingPageGeometry OutputGeometry(EditingPageGeometry source, EditingRectangle crop)
    {
        Validate(); if (!source.AllowsCrop(crop)) throw new ArgumentException("Crop lies outside source bounds.", nameof(crop));
        return QuarterTurns % 2 == 0 ? source with { Width = crop.Width, Height = crop.Height } :
            new(crop.Height, crop.Width, source.DpiY, source.DpiX, source.Space);
    }
    /// <summary>Shared finite-coordinate guard; off-page annotations remain representable until explicit clipping.</summary>
    private void ValidatePoint(EditingPoint point, EditingRectangle crop)
    {
        Validate(); if (!crop.IsFinite || crop.Width <= 0 || crop.Height <= 0 || !double.IsFinite(point.X) || !double.IsFinite(point.Y))
            throw new ArgumentException("Transform coordinates must be finite and crop must be positive.");
    }
}
