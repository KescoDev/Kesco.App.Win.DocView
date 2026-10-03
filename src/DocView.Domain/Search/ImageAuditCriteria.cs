namespace DocView.Domain;

/// <summary>Recorded actor roles on one stored image, not a document's signature authors.</summary>
public enum ImageActorRole
{
    /// <summary>Employee who archived the image.</summary>
    Creator,
    /// <summary>Employee who last edited the image.</summary>
    Editor,
    /// <summary>Employee who last changed its storage assignment.</summary>
    StorageEditor
}
/// <summary>Recorded image lifecycle dates; calendar bounds follow the legacy date-search contract.</summary>
public enum ImageDateRole
{
    /// <summary>Recorded archival date.</summary>
    Archived,
    /// <summary>Recorded last image edit.</summary>
    Modified,
    /// <summary>Recorded last storage assignment change.</summary>
    StorageModified
}

/// <summary>Matches any explicit actor in a recorded image role; legacy image actor lists always use OR.</summary>
/// <remarks>Participates in the same-image metadata group with dates, measurements, format and positive storage.</remarks>
public sealed class ImageActorCriterion : DocumentCriterion
{
    /// <summary>Recorded role being filtered.</summary>
    public ImageActorRole Role { get; }
    /// <summary>Immutable explicit actor identities.</summary>
    public IReadOnlyList<int> Employees { get; }
    /// <summary>Captures nonempty identities; empty optional storage-actor XML is handled as image existence by the parser.</summary>
    public ImageActorCriterion(ImageActorRole role,IReadOnlyList<int> employees)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        Role=role; Employees=new DocumentIdsCriterion(employees).Ids;
    }
}

/// <summary>Filters one image's lifecycle date using an inclusive lower and exclusive next-day upper bound.</summary>
public sealed class ImageDateCriterion : DocumentCriterion
{
    /// <summary>Date role being filtered.</summary>
    public ImageDateRole Role { get; }
    /// <summary>Captured calendar bounds; both null means a missing recorded date.</summary>
    public DocumentDateCriterion Bounds { get; }
    /// <summary>Retains validated calendar bounds without UI or provider dependencies.</summary>
    public ImageDateCriterion(ImageDateRole role,DocumentDateCriterion bounds)
    {
        if (!Enum.IsDefined(role)) throw new ArgumentOutOfRangeException(nameof(role));
        ArgumentNullException.ThrowIfNull(bounds); Role=role; Bounds=bounds;
    }
}
