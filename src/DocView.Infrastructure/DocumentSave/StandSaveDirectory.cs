using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Explicit simulator type facts, independent of native SQL directories and electronic-form integrations.</summary>
public sealed record StandSaveType(int TypeId, bool HasCustomName, bool CountryConfirmationRequired, ImmutableArray<int> PrintedFormIds)
{
    /// <summary>Explicit fixture default for the requisites transition; null preserves the user's existing protection.</summary>
    public bool? DefaultProtection { get; init; }
}

/// <summary>Immutable current fixture authority for standalone save review; numeric IDs grant no native authority.</summary>
/// <remarks>The fixture controller may replace the whole snapshot to simulate revocation/directory changes.
/// The save owner rechecks it before publication. Persons preserve creation's any-visible semantics; storage IDs
/// describe paper locations, not file paths. No credentials, server URLs or document bodies belong here.</remarks>
public sealed record StandSaveDirectory(bool ActorEnabled, ImmutableArray<StandSaveType> Types,
    ImmutableArray<int> VisiblePersonIds, ImmutableArray<int> OriginalStorageIds)
{
    /// <summary>Explicit fixture attribution for newly edited notes; null means no authenticated stand author.</summary>
    public string? AnnotationAuthorName { get; init; }
    /// <summary>Rejects incomplete or oversized fixtures before they can participate in admission.</summary>
    public void Validate()
    {
        if (AnnotationAuthorName is { } label && (string.IsNullOrWhiteSpace(label) ||
                label.Length > DocumentEditingState.MaximumAnnotationLabelCharacters || label.Contains('\0')) ||
            Types.IsDefault || Types.Length > 4096 || Types.Any(x => x is null || x.TypeId <= 0 || x.PrintedFormIds.IsDefault ||
            x.PrintedFormIds.Length > 1024 || x.PrintedFormIds.Any(id => id <= 0) || x.PrintedFormIds.Distinct().Count() != x.PrintedFormIds.Length) ||
            Types.Select(x => x.TypeId).Distinct().Count() != Types.Length ||
            Types.SelectMany(x => x.PrintedFormIds).Distinct().Count() != Types.Sum(x => x.PrintedFormIds.Length) ||
            VisiblePersonIds.IsDefault || VisiblePersonIds.Length > 8192 ||
            VisiblePersonIds.Any(id => id <= 0) || VisiblePersonIds.Distinct().Count() != VisiblePersonIds.Length ||
            OriginalStorageIds.IsDefault || OriginalStorageIds.Length > 4096 || OriginalStorageIds.Any(id => id <= 0) ||
            OriginalStorageIds.Distinct().Count() != OriginalStorageIds.Length) throw new ArgumentException("Invalid standalone directory fixtures.");
    }
    /// <summary>Prevents accidental disclosure of directory selections through record formatting.</summary>
    public override string ToString() => nameof(StandSaveDirectory);
}

/// <summary>Explicit post-publication simulator fault checkpoints; faults never authorize a replay.</summary>
public enum StandSaveFaultPoint
{
    /// <summary>Actual allocated private identities and captured intent are durable.</summary>
    CatalogReserved,
    /// <summary>Immutable canonical file is sealed; its catalog pointer is not yet published.</summary>
    FilePublished,
    /// <summary>Document/image/main pointers are durable, before dispatch response.</summary>
    CatalogPublished,
    /// <summary>Exact person-group proof is durable.</summary>
    PersonsPublished,
    /// <summary>Exact whole direct-link-group proof is durable.</summary>
    LinksPublished,
    /// <summary>Exact registered fax/image association and required-group proof are durable.</summary>
    FaxPublished,
    /// <summary>Deletion capture is checked, before its atomic private metadata/proof publication.</summary>
    ImageDeleteBeforePublish,
    /// <summary>Deleted metadata and historical proof are durable, before the caller receives its result.</summary>
    ImageDeleteAfterPublish,
    /// <summary>Explicit continuation identity/review is durable; no missing required group has been attempted yet.</summary>
    CompletionAttemptRecorded
}
