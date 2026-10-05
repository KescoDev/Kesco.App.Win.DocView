using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Infrastructure;

/// <summary>Private bounded standalone authority snapshot; native DB and operational journals never receive these requisites.</summary>
internal sealed record StandSaveCatalog(Guid CatalogId, int ActorId, int ArchiveId, string StandRoot, long Revision,
    int NextDocumentId, int NextImageId, int NextPersonRoleId, int NextSignatureId, ImmutableArray<StandSavedDocument> Documents,
    ImmutableArray<StandSavedImage> Images, ImmutableArray<StandCatalogOperation> Operations,
    ImmutableArray<StandCatalogLink> Links, ImmutableArray<StandCatalogFax> Faxes, int Version = 1)
{
    /// <summary>Immutable historical deletion evidence; current Images excludes these IDs while canonical files remain intact.</summary>
    public ImmutableArray<StandDeletedImage> DeletedImages { get; init; } = [];
    /// <summary>Bounded immutable companion captures/dispositions; absent in older version1 records and never implicitly replayed.</summary>
    public ImmutableArray<StandSavedRemainder> Remainders { get; init; } = [];
    /// <summary>Explicit immutable acquisition defaults; these records grant no selected-file or save authority.</summary>
    public ImmutableArray<StandFaxAcquisition> FaxAcquisitions { get; init; } = [];
    /// <summary>Actual private acquisition source intent/seal; independent from facts and completed associations.</summary>
    public ImmutableArray<StandFaxSource> FaxSources { get; init; } = [];
    /// <summary>Immutable whole-form replacements; retained old content files are not ordinary deletion receipts.</summary>
    public ImmutableArray<StandPrintedReplacement> PrintedReplacements { get; init; } = [];
    /// <summary>Immutable explicit missing-group approvals; restart never executes these historical records.</summary>
    public ImmutableArray<StandCompletionAttempt> CompletionAttempts { get; init; } = [];
    public override string ToString() => nameof(StandSaveCatalog);
}

/// <summary>Private same-CAS metadata deletion proof; origin comes from the enclosing validated catalog, never JSON polymorphism.</summary>
internal sealed record StandDeletedImage(Guid OperationId, int ImageId, Guid ContentOperationId,
    DocumentPropertySnapshot BeforeProperties, ImmutableArray<DocumentImageMetadata> BeforeImages, int? BeforeMainImageId,
    DocumentPropertySnapshot AfterProperties, ImmutableArray<DocumentImageMetadata> AfterImages, int? AfterMainImageId, DateTime DeletedAt)
{
    public override string ToString() => nameof(StandDeletedImage);
}

/// <summary>Actual standalone document revision; an ID alone grants no native or simulator permission.</summary>
internal sealed record StandSavedDocument(DocumentPropertySnapshot Metadata, int? MainImageId)
{
    public override string ToString() => nameof(StandSavedDocument);
}

/// <summary>Current standalone rendition pointer; operation binds its immutable canonical bytes and exact sealed stage.</summary>
internal sealed record StandSavedImage(DocumentImageMetadata Metadata, Guid OperationId)
{
    public override string ToString() => nameof(StandSavedImage);
}

/// <summary>Private simulated file-publication state, separate from the non-PII coordinator journal phases.</summary>
internal enum StandCatalogSavePhase
{
    /// <summary>Actual private identities/intent are durable; no saved content is proven.</summary>
    Reserved,
    /// <summary>File publication and the canonical catalog pointer completed; independent reopen/probe is still required.</summary>
    FileCommitted,
    /// <summary>All required groups have durable exact observations, separate from optional follow-ups.</summary>
    Finalized
}

/// <summary>Durable exact operation intent/evidence, deliberately without a replayable preparation source/draft graph.</summary>
/// <remarks>Reserved identities are real private allocations but not saved-document success. The owner must never
/// replay a file dispatch for an existing operation. Captured requisites remain in this private record only.</remarks>
internal sealed record StandCatalogOperation(Guid OperationId, DocumentSaveIdentities Identities, DocumentSaveStage Stage,
    DocumentSaveIntent Intent, StandCatalogSavePhase Phase, DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed,
    DocumentPropertySnapshot? PriorDocument, DocumentImageMetadata? PriorImage, StandCatalogSource? Source,
    ImmutableArray<StandCatalogLinkIntent> Links, DocumentSaveFax? Fax, StandCatalogCompletion Proof)
{
    /// <summary>Durable one-shot finalization barrier; restart may observe groups but cannot implicitly execute missing ones.</summary>
    public bool FinalizationStarted { get; init; }
    /// <summary>Exact registered acquisition source used by this operation, never inferred from an integer fax ID.</summary>
    public Guid? FaxSourceId { get; init; }
    /// <summary>Exact full target images/main/old content owners pinned before repeated printed-form dispatch.</summary>
    public StandPrintedReplacementCapture? PrintedReplacement { get; init; }
    public override string ToString() => nameof(StandCatalogOperation);
}

/// <summary>Captured same-catalog source revision; it carries no filesystem pathname or executable replay instruction.</summary>
internal sealed record StandCatalogSource(Guid CatalogId, DocumentImageMetadata Image, DocumentPropertySnapshot Properties)
{
    public override string ToString() => nameof(StandCatalogSource);
}

/// <summary>Private first-source/companion mapping with flattened provenance; no abstract origin or executable first request is serialized.</summary>
internal sealed record StandSavedRemainder(Guid RetentionOperationId, DocumentSaveJournalEntry First, Guid DraftId,
    long GraphRevision, StandCatalogSource Source, DocumentSaveArtifact Artifact, DocumentSaveRemainderPersistenceState State,
    StandSavedRemainderSecond? Second)
{
    public override string ToString() => nameof(StandSavedRemainder);
}

/// <summary>Historical second barrier; exact submitted artifact token remains distinct from a later recovered working copy.</summary>
internal sealed record StandSavedRemainderSecond(Guid OperationId, DocumentSaveArtifact Artifact, StandCatalogSource Source)
{
    /// <summary>Monotonic actual no-dispatch response; it fences future allocation of this second ID.</summary>
    public DocumentSaveResult? PreAdmissionRejection { get; init; }
    public override string ToString() => nameof(StandSavedRemainderSecond);
}

/// <summary>Captured same-catalog direct-link target, validated again by the finalization owner.</summary>
internal sealed record StandCatalogLinkIntent(int TargetId, DocumentPropertySnapshot Baseline, CatalogLinkDirection Direction, int? FieldId)
{
    public override string ToString() => nameof(StandCatalogLinkIntent);
}

/// <summary>Actual direct relation in the standalone catalog; existing server procedures are not called.</summary>
internal sealed record StandCatalogLink(int BasisId, int ResultId, int? FieldId);
/// <summary>Exact simulated fax/image association; it does not invent a one-image-per-fax invariant.</summary>
internal sealed record StandCatalogFax(int FaxId, bool Incoming, int ImageId);

/// <summary>Private registered fax facts; enclosing catalog binds the actor/namespace without abstract-origin JSON.</summary>
/// <remarks>Addresses/names are fixture display data, not diagnostics. Association is read independently
/// from current Faxes; this record contains no source path, file token, save request or archived identity.</remarks>
internal sealed record StandFaxAcquisition(int FaxId, bool Incoming, int FolderId, DateTime TransferEndedAt,
    string SenderAddress, int SenderPersonId, string SenderName, int RecipientPersonId, string RecipientName)
{
    public override string ToString() => nameof(StandFaxAcquisition);
}

/// <summary>Intent-before-copy and independently acknowledged persistent TIFF/PDF fixture source.</summary>
internal sealed record StandFaxSource(Guid SourceId, int FaxId, DocumentSaveArtifact Artifact, bool Sealed)
{
    public override string ToString() => nameof(StandFaxSource);
}

/// <summary>Immutable pre-dispatch full image revision and old canonical owners; properties come from PriorDocument.</summary>
internal sealed record StandPrintedReplacementCapture(ImmutableArray<StandSavedImage> Images, int? MainImageId)
{
    public override string ToString() => nameof(StandPrintedReplacementCapture);
}

/// <summary>Historical full-form replacement, flattened for private serialization without abstract read-context JSON.</summary>
internal sealed record StandPrintedReplacement(Guid OperationId, int FormId, DocumentPropertySnapshot BeforeProperties,
    ImmutableArray<DocumentImageMetadata> BeforeImages, int? BeforeMainImageId, DocumentPropertySnapshot AfterProperties,
    ImmutableArray<DocumentImageMetadata> AfterImages, int? AfterMainImageId, int NewImageId, bool MakeMain, DateTime ReplacedAt)
{
    public override string ToString() => nameof(StandPrintedReplacement);
}

/// <summary>Actual durable required-group observations; completion flags cannot be inferred from unrelated current rows.</summary>
internal sealed record StandCatalogCompletion(DocumentPropertySnapshot? Properties, ImmutableArray<StandCatalogLink> Links, StandCatalogFax? Fax)
{
    public override string ToString() => nameof(StandCatalogCompletion);
}

/// <summary>Strictly mapped private whole-record revision and conditional publication evidence.</summary>
internal sealed record StandCatalogRevision(StandSaveCatalog State, string Sha256)
{
    public override string ToString() => nameof(StandCatalogRevision);
}

/// <summary>Private flattened current-state approval captured before missing-group effects, without executable save input.</summary>
internal sealed record StandCompletionAttempt(Guid AttemptId, Guid OperationId, long ReviewedRevision,
    DocumentSaveRequiredSteps Completed, DocumentPropertySnapshot Properties, DocumentImageMetadata Image, int? MainImageId,
    ImmutableArray<DocumentSaveCompletionLink> Links, ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    public override string ToString() => nameof(StandCompletionAttempt);
}
