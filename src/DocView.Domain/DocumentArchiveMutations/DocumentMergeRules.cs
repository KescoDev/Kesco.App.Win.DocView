using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Captured authorized metadata for source merge choice and immediate image-deletion guards.</summary>
/// <remarks>Neither this metadata nor its read origin is permission or a complete server transfer inventory.
/// Application must recheck full baselines/current history and proven provider capability before mutation.</remarks>
public sealed record DocumentMergeFacts(DocumentReadContext Origin, DocumentPropertySnapshot Properties,
    ImmutableArray<DocumentImageMetadata> Images, int? MainImageId)
{
    /// <summary>Checks bounded consistent identities without resolving files, messages or financial transfer semantics.</summary>
    public void Validate()
    {
        if (Origin is null || Properties is not { Values: not null } properties || properties.DocumentId <= 0 || properties.ActorId <= 0 ||
            properties.Values.TypeId <= 0 || properties.Values.Name is null || properties.Values.Name.Length > 100 ||
            properties.Values.Number is null || properties.Values.Number.Length > 50 ||
            properties.Values.Description is null || properties.Values.Description.Length > 500 ||
            properties.Signatures.IsDefault || properties.Signatures.Length > 4096 || properties.Signatures.Any(x => x is null || x.Id <= 0) ||
            properties.Persons.IsDefault || properties.Persons.Length > 1024 || properties.Persons.Any(x => x is null || x.Id <= 0 || x.PersonId <= 0) ||
            Origin is SimulatorDocumentContext stand && stand.ActorId != properties.ActorId || Images.IsDefault || Images.Length > 1024 ||
            MainImageId is <= 0 || Images.Any(x => x is null || x.ImageId <= 0 || x.DocumentId != properties.DocumentId) ||
            Images.Select(x => x.ImageId).Distinct().Count() != Images.Length ||
            MainImageId is { } main && !Images.Any(x => x.ImageId == main))
            throw new ArgumentException("Invalid captured archive mutation facts.");
    }

    /// <summary>Excludes document requisites/signatures from accidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentMergeFacts);

    /// <summary>Compares every captured property/capability, ordered image revision and main pointer without array-reference equality.</summary>
    public bool HasSameRevision(DocumentMergeFacts other) => other is not null && Origin == other.Origin &&
        Properties.HasSameRevision(other.Properties) && MainImageId == other.MainImageId && Images.SequenceEqual(other.Images);
}

/// <summary>Closed client review outcomes; Ready is a valid choice intent, never server mutation authority.</summary>
public enum DocumentArchiveMutationIssue
{
    /// <summary>The detached source choices satisfy immediate rules.</summary>
    None,
    /// <summary>At least one document lacks the required current write capability.</summary>
    Denied,
    /// <summary>Both documents have noninternal signatures and source Similar forbids merging them.</summary>
    BothSigned,
    /// <summary>The explicit choice conflicts with source's automatic surviving document.</summary>
    InvalidChoice,
    /// <summary>Both descriptions are nonempty and an explicit description is still required.</summary>
    DescriptionRequired,
    /// <summary>The chosen description exceeds its existing field limit.</summary>
    DescriptionTooLong,
    /// <summary>The exact captured image is absent.</summary>
    ImageMissing,
    /// <summary>An ordinary main image cannot be removed through the original procedure.</summary>
    MainImage,
    /// <summary>Any signature belongs to the exact image, including internal-use101.</summary>
    ImageSigned,
    /// <summary>Removing the image would leave neither electronic data nor an image.</summary>
    LastContent
}

/// <summary>Original explicit merge warnings for the selected removed document.</summary>
public enum DocumentMergeWarning
{
    /// <summary>Both removed and surviving documents contain electronic data.</summary>
    BothElectronicForms,
    /// <summary>Removed electronic data belongs to a different document type.</summary>
    DifferentTypes
}

/// <summary>Private detached merge choice and source warnings; no transfer mapping or actual server result is implied.</summary>
public sealed record DocumentMergePlan(int SurvivingDocumentId, int RemovedDocumentId, string? Description,
    bool RequiresRemovedChoice, bool RequiresDescriptionChoice, ImmutableArray<DocumentMergeWarning> Warnings,
    DocumentArchiveMutationIssue Issue)
{
    /// <summary>Excludes private description/identities from accidental interpolation.</summary>
    public override string ToString() => nameof(DocumentMergePlan);
}

/// <summary>Source Similar/MergeDocs preferences and immediate image-delete restrictions, independent of SQL/UI.</summary>
/// <remarks>Used by B13 portable choice state. Preserves noninternal signed preference, one-EForm preference,
/// default first-document removal and source EForm/type warnings. Actual master transfer/procedure/history
/// rules remain provider-owned; these rules never execute or authorize a server/file operation.</remarks>
public static class DocumentMergeRules
{
    /// <summary>Returns a captured choice plan; automatic signed/EForm preferences cannot be reversed by a delayed UI selection.</summary>
    public static DocumentMergePlan Review(DocumentMergeFacts first, DocumentMergeFacts second,
        int? removedDocumentId = null, string? chosenDescription = null, string? firstDescriptionInput = null)
    {
        ArgumentNullException.ThrowIfNull(first); ArgumentNullException.ThrowIfNull(second); first.Validate(); second.Validate();
        if (first.Properties.DocumentId == second.Properties.DocumentId || first.Properties.ActorId != second.Properties.ActorId ||
            (first.Origin is SimulatorDocumentContext) != (second.Origin is SimulatorDocumentContext) ||
            first.Origin is SimulatorDocumentContext && first.Origin != second.Origin)
            throw new ArgumentException("Merge requires distinct same-namespace actor captures.");
        bool signedFirst = first.Properties.HasNonInternalSignature, signedSecond = second.Properties.HasNonInternalSignature;
        int? automaticSurvivor = signedFirst != signedSecond ? (signedFirst ? first.Properties.DocumentId : second.Properties.DocumentId) :
            first.Properties.HasElectronicData != second.Properties.HasElectronicData
                ? (first.Properties.HasElectronicData ? first.Properties.DocumentId : second.Properties.DocumentId) : null;
        int removed = automaticSurvivor is { } survivor
            ? (survivor == first.Properties.DocumentId ? second.Properties.DocumentId : first.Properties.DocumentId)
            : removedDocumentId ?? first.Properties.DocumentId;
        if (removed != first.Properties.DocumentId && removed != second.Properties.DocumentId ||
            automaticSurvivor is not null && removedDocumentId is { } selected && selected != removed)
            return new(0, 0, null, automaticSurvivor is null, false, [], DocumentArchiveMutationIssue.InvalidChoice);
        var deleted = removed == first.Properties.DocumentId ? first : second;
        var surviving = ReferenceEquals(deleted, first) ? second : first;
        var warnings = ImmutableArray.CreateBuilder<DocumentMergeWarning>();
        if (deleted.Properties.HasElectronicData)
        {
            if (surviving.Properties.HasElectronicData) warnings.Add(DocumentMergeWarning.BothElectronicForms);
            if (deleted.Properties.Values.TypeId != surviving.Properties.Values.TypeId) warnings.Add(DocumentMergeWarning.DifferentTypes);
        }
        string a = firstDescriptionInput ?? first.Properties.Values.Description, b = second.Properties.Values.Description;
        bool descriptionChoice = a.Length != 0 && b.Length != 0;
        string? description = chosenDescription ?? (descriptionChoice ? null : a.Length != 0 ? a : b);
        var issue = first.Properties.AllowedFields != DocumentPropertyFields.All || second.Properties.AllowedFields != DocumentPropertyFields.All
            ? DocumentArchiveMutationIssue.Denied : signedFirst && signedSecond ? DocumentArchiveMutationIssue.BothSigned :
            description is null ? DocumentArchiveMutationIssue.DescriptionRequired : description.Length > 500
                ? DocumentArchiveMutationIssue.DescriptionTooLong : DocumentArchiveMutationIssue.None;
        return new(surviving.Properties.DocumentId, deleted.Properties.DocumentId, description, automaticSurvivor is null,
            descriptionChoice, warnings.ToImmutable(), issue);
    }

    /// <summary>Rejects source ordinary-main/signature and last-content deletion before asking for server/history authority.</summary>
    public static DocumentArchiveMutationIssue ReviewImageDeletion(DocumentMergeFacts facts, int imageId)
    {
        ArgumentNullException.ThrowIfNull(facts); facts.Validate(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(imageId);
        if (facts.Properties.AllowedFields != DocumentPropertyFields.All) return DocumentArchiveMutationIssue.Denied;
        var image = facts.Images.SingleOrDefault(x => x.ImageId == imageId);
        if (image is null) return DocumentArchiveMutationIssue.ImageMissing;
        if (facts.MainImageId == imageId && !image.IsPrinted) return DocumentArchiveMutationIssue.MainImage;
        if (facts.Properties.Signatures.Any(x => x.ImageId == imageId)) return DocumentArchiveMutationIssue.ImageSigned;
        if (!facts.Properties.HasElectronicData && facts.Images.Length == 1) return DocumentArchiveMutationIssue.LastContent;
        return DocumentArchiveMutationIssue.None;
    }
}
