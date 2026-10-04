namespace DocView.Imaging.Contracts;

/// <summary>Private metadata-only author scan of one immutable artifact, substituting hydrated draft groups in Application.</summary>
/// <remarks>Indices are unique ascending native indices, including recoverable deleted pages. No UI authority,
/// pixels or document text crosses this protocol. The provider owns the source and process deadline.</remarks>
public sealed record AnnotationGroupRequest(string FilePath, long ExpectedBytes, string Format, int ExpectedPages,
    int[] Pages, int? SourceCodePage, int[]? ValidationOnlyPages = null, int Version = 1);

/// <summary>Complete Start/Group/Ready sequence or a fixed terminal error; group labels must never be logged.</summary>
public sealed record AnnotationGroupReply(string Kind, int Count, int Position, string? Group = null, string? Error = null, int Version = 1);

/// <summary>Shared bounds for full-document metadata without full-document images or unbounded string frames.</summary>
public static class AnnotationGroupProtocol
{
    /// <summary>At most100000 native indices and their validation-only subset, plus one bounded trusted source path.</summary>
    public const int MaximumRequestBytes = 2 * 1024 * 1024;
    /// <summary>One escaped label frame, independent of document/page size.</summary>
    public const int MaximumReplyBytes = 32 * 1024;
    /// <summary>Same unique-label budget as the portable visibility filter.</summary>
    public const int MaximumGroups = 4096;
    /// <summary>Aggregate distinct-label character charge, including cross-artifact merging.</summary>
    public const int MaximumCharacters = 8 * 1024 * 1024;
    /// <summary>Validates trusted facts and monotonic indices before opening source resources.</summary>
    public static void Validate(AnnotationGroupRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Version != 1 || string.IsNullOrWhiteSpace(request.FilePath) || request.FilePath.Length > 2048 ||
            !Path.IsPathFullyQualified(request.FilePath) || request.ExpectedBytes is <= 0 or > SourcePreparationProtocol.MaximumSourceBytes ||
            !NativeSourceFormat.IsSupported(request.Format) || request.ExpectedPages is < 1 or > SourcePreparationProtocol.MaximumPages ||
            request.Format == "TIF" && request.ExpectedPages > short.MaxValue + 1 ||
            NativeSourceFormat.IsRaster(request.Format) && request.ExpectedPages != 1 || request.SourceCodePage is <= 0 ||
            request.Pages is null || request.Pages.Length is < 1 or > SourcePreparationProtocol.MaximumPages)
            throw new ArgumentException("Invalid annotation group request.");
        int previous = -1;
        foreach (int index in request.Pages)
        {
            if (index <= previous || index >= request.ExpectedPages) throw new ArgumentException("Invalid annotation group indices.");
            previous = index;
        }
        if (request.ValidationOnlyPages is { } validation)
        {
            if (validation.Length > request.Pages.Length) throw new ArgumentException("Invalid annotation validation indices.");
            previous = -1;
            foreach (int index in validation)
            {
                if (index <= previous || Array.BinarySearch(request.Pages, index) < 0) throw new ArgumentException("Invalid annotation validation indices.");
                previous = index;
            }
        }
    }
    /// <summary>Validates content without normalization; null/empty are not selectable source groups.</summary>
    public static void ValidateGroup(string group)
    {
        if (string.IsNullOrEmpty(group) || group.Length > AnnotationInspectionProtocol.MaximumLabelCharacters || group.Contains('\0'))
            throw new InvalidDataException("Invalid annotation group label.");
    }
}
