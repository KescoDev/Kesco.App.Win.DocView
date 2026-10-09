using DocView.Domain;

namespace DocView.Application;

/// <summary>Single local main-view position, applicable only to an already reauthorized matching image revision.</summary>
public sealed record LastImageViewport(int DocumentId, int ImageId, long ModifiedTicks, long Bytes,
    int Page, int Rotation, int Resolution, double Horizontal, double Vertical)
{
    /// <summary>Original saved-version stamp in addition to the mutable image modification stamp.</summary>
    public long SavedTicks { get; init; }
    /// <summary>Rejects invalid/bounded identity and geometry before a profile can alter an existing view.</summary>
    public void Validate()
    {
        if (DocumentId <= 0 || ImageId <= 0 || ModifiedTicks < 0 || ModifiedTicks > DateTime.MaxValue.Ticks ||
            SavedTicks < 0 || SavedTicks > DateTime.MaxValue.Ticks || Bytes < 0 ||
            Page is < 0 or > 1000000 || Rotation is < 0 or > 3 || Resolution is < 800 or > 3200 ||
            !double.IsFinite(Horizontal) || Horizontal is < 0 or > 1 || !double.IsFinite(Vertical) || Vertical is < 0 or > 1)
            throw new InvalidDataException("Invalid saved image viewport.");
    }
    /// <summary>Identity is a hint only; caller has already obtained original authorized image metadata.</summary>
    public bool Matches(int documentId, DocumentImageMetadata image) => DocumentId == documentId &&
        image.DocumentId == documentId && ImageId == image.ImageId && ModifiedTicks == image.ModifiedAt.Ticks && SavedTicks == image.SavedAt.Ticks &&
        Bytes == image.Bytes && image.Pages > 0 && Page < image.Pages;
}
