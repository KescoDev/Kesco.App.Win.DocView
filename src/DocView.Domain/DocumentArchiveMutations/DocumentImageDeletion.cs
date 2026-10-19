namespace DocView.Domain;

/// <summary>Captured confirmed image-deletion intent, distinct from document/form deletion and file saving.</summary>
/// <remarks>Operation identity is retained after submission. Source main/signature/last-content guards are
/// immediate review only; provider rechecks current authority/history and owns durable outcome evidence.</remarks>
public sealed record DocumentImageDeletionRequest(Guid OperationId, DocumentMergeFacts Original, int ImageId)
{
    /// <summary>Checks bounded same-document identity; this does not authorize deletion or inspect archive files.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Original is null) throw new ArgumentException("Invalid image-deletion capture.");
        Original.Validate(); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(ImageId);
        if (!Original.Images.Any(x => x.ImageId == ImageId)) throw new ArgumentException("Deleted image is outside the capture.");
    }
    /// <summary>Excludes document requisites and image captions from accidental diagnostic formatting.</summary>
    public override string ToString() => nameof(DocumentImageDeletionRequest);
}

/// <summary>Historical exact deletion evidence; After is not a current document baseline or file-deletion proof.</summary>
/// <remarks>Provider retains this evidence after later document changes. The canonical file remains owned
/// by its original save operation; this receipt grants neither cleanup nor undo/reinsertion permission.</remarks>
public sealed record DocumentImageDeletionReceipt(Guid OperationId, DocumentMergeFacts Before, int ImageId,
    DocumentMergeFacts After, DateTime DeletedAt)
{
    /// <summary>Checks exact removed identity and unchanged other images; server/provider owns main/audit updates.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Before is null || After is null || DeletedAt.Kind != DateTimeKind.Utc)
            throw new ArgumentException("Invalid image-deletion receipt.");
        Before.Validate(); After.Validate();
        if (Before.Origin != After.Origin || Before.Properties.DocumentId != After.Properties.DocumentId ||
            Before.Properties.ActorId != After.Properties.ActorId || !Before.Images.Any(x => x.ImageId == ImageId) ||
            After.Images.Any(x => x.ImageId == ImageId) ||
            !Before.Images.Where(x => x.ImageId != ImageId).SequenceEqual(After.Images))
            throw new ArgumentException("Deletion proof differs from the captured image set.");
        if (DocumentMergeRules.ReviewImageDeletion(Before, ImageId) != DocumentArchiveMutationIssue.None ||
            !After.Properties.HasElectronicData && After.Images.IsEmpty ||
            After.Properties.ModifiedBy != Before.Properties.ActorId || After.Properties.ModifiedAt != DeletedAt ||
            !Before.Properties.HasSameRevision(After.Properties with
            { ModifiedBy = Before.Properties.ModifiedBy, ModifiedAt = Before.Properties.ModifiedAt }))
            throw new ArgumentException("Deletion changed fields outside the provider main/audit contract.");
        if (Before.MainImageId != ImageId && After.MainImageId != Before.MainImageId ||
            Before.MainImageId == ImageId && (After.Images.IsEmpty ? After.MainImageId is not null :
                After.MainImageId is null || After.Images.Single(x => x.ImageId == After.MainImageId).SavedAt != After.Images.Min(x => x.SavedAt)))
            throw new ArgumentException("Deletion main pointer differs from the source earliest-saved rule.");
    }
    /// <summary>Keeps full private before/after metadata out of accidental logs.</summary>
    public override string ToString() => nameof(DocumentImageDeletionReceipt);
}

/// <summary>Closed deletion outcomes; only Completed includes independently retained exact evidence.</summary>
public enum DocumentImageDeletionOutcome
{
    /// <summary>The current invocation was refused; it does not prove absence of a historical operation.</summary>
    Rejected,
    /// <summary>Exact historical evidence confirms removal from current metadata, without physical file deletion.</summary>
    Completed,
    /// <summary>Response/evidence is incomplete; only exact-ID read-only recovery is allowed.</summary>
    OutcomeUnknown
}

/// <summary>One deletion observation; no outcome permits automatic replay of the submitted request.</summary>
public sealed record DocumentImageDeletionResult(Guid OperationId, DocumentSaveBackend Backend,
    DocumentImageDeletionOutcome Outcome, DocumentSaveIssue Issue, DocumentImageDeletionReceipt? Receipt = null)
{
    /// <summary>True only for internally consistent positive exact evidence, never a displayed confirmation.</summary>
    public bool IsComplete => Outcome == DocumentImageDeletionOutcome.Completed && Issue == DocumentSaveIssue.None && Receipt is not null;
    /// <summary>A safe diagnostic representation; full private receipts are not expanded.</summary>
    public override string ToString() => nameof(DocumentImageDeletionResult);
}
