namespace DocView.Domain;

/// <summary>Stored image measurements searchable without decoding a file.</summary>
public enum ImageMeasurement
{
    /// <summary>Compressed file length recorded in bytes, not expanded raster memory.</summary>
    SizeBytes,
    /// <summary>Recorded number of pages in one image file.</summary>
    Pages
}

/// <summary>Inclusive recorded image measurement bounds; reversed bounds deliberately match nothing.</summary>
/// <remarks>All image ranges, formats and positive storage conditions in a query must hold for
/// one image. Null bounds are open-ended; both null is invalid. Legacy integer metadata is used
/// directly without rounding, unit guessing, reading files or changing the recorded measurements.</remarks>
public sealed class ImageRangeCriterion : DocumentCriterion
{
    /// <summary>Stored measurement to compare.</summary>
    public ImageMeasurement Measurement { get; }
    /// <summary>Inclusive lower bound, if present.</summary>
    public int? Minimum { get; }
    /// <summary>Inclusive upper bound, if present.</summary>
    public int? Maximum { get; }
    /// <summary>Captures integer bounds independently of database and presentation.</summary>
    public ImageRangeCriterion(ImageMeasurement measurement, int? minimum, int? maximum)
    {
        if (!Enum.IsDefined(measurement)) throw new ArgumentOutOfRangeException(nameof(measurement));
        if (minimum is null && maximum is null) throw new ArgumentException("An image range needs a bound.");
        Measurement = measurement; Minimum = minimum; Maximum = maximum;
    }
    /// <summary>Tests one stored value; shared simulator/unit-test contract for inclusive boundaries.</summary>
    public bool Matches(int value) => (!Minimum.HasValue || value >= Minimum) && (!Maximum.HasValue || value <= Maximum);
}

/// <summary>Search selection for the two formats permitted in database storage.</summary>
public enum StoredImageFormatSelection
{
    /// <summary>Either permitted format; preserves legacy absence of a format restriction.</summary>
    Any,
    /// <summary>TIFF, stored as TIF.</summary>
    Tiff,
    /// <summary>PDF.</summary>
    Pdf
}

/// <summary>Requires an image in a selected stored format, on the same image as other metadata filters.</summary>
/// <remarks>DIV-023 clarification: only TIF/PDF are stored; other locally opened formats must be
/// converted before database persistence. Any is still image existence, not an unrestricted document search.</remarks>
public sealed class ImageFormatCriterion : DocumentCriterion
{
    /// <summary>One format or both permitted stored formats.</summary>
    public StoredImageFormatSelection Selection { get; }
    /// <summary>Rejects unknown typed selections; XML parsing preserves its original representation separately.</summary>
    public ImageFormatCriterion(StoredImageFormatSelection selection)
    {
        if (!Enum.IsDefined(selection)) throw new ArgumentOutOfRangeException(nameof(selection));
        Selection = selection;
    }
}
