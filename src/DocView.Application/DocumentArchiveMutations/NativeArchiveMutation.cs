using DocView.Domain;

namespace DocView.Application;

/// <summary>Original distinct document, electronic-data and master transfer workflows.</summary>
public enum NativeArchiveMutationKind
{
    /// <summary>Original master whole-document deletion with replacement -1.</summary>
    DocumentDelete,
    /// <summary>Original electronic-data delete, or explicitly confirmed whole-document branch.</summary>
    ElectronicFormDelete,
    /// <summary>Original properties-dialog merge and master transfer.</summary>
    Merge
}

/// <summary>Full immutable confirmed native targets; never a current UI selection or physical-file cleanup permission.</summary>
public sealed record NativeArchiveMutationRequest(Guid OperationId, NativeArchiveMutationKind Kind, DocumentMergeFacts First,
    DocumentMergeFacts? Second = null, DocumentMergePlan? Merge = null, bool WholeDocumentConfirmed = false)
{
    /// <summary>Actual source whole-document branch; mixed ordinary/printed images do not become client deletions.</summary>
    public bool DeletesWholeDocument => Kind == NativeArchiveMutationKind.DocumentDelete || Kind == NativeArchiveMutationKind.ElectronicFormDelete && First.Images.All(image => image.IsPrinted);
    /// <summary>Checks identity and exact source merge choices before reads or effects.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || !Enum.IsDefined(Kind) || First is null || First.Origin is SimulatorDocumentContext)
            throw new ArgumentException("Invalid native archive mutation capture.");
        First.Validate();
        if ((Kind == NativeArchiveMutationKind.Merge) != (Second is not null && Merge is not null) ||
            Kind != NativeArchiveMutationKind.Merge && (Second is not null || Merge is not null))
            throw new ArgumentException("Contradictory mutation targets.");
        if (Second is { } second)
        {
            second.Validate(); var review = DocumentMergeRules.Review(First, second, Merge!.RemovedDocumentId, Merge.Description);
            if (second.Origin is SimulatorDocumentContext || review.Issue != DocumentArchiveMutationIssue.None ||
                review.SurvivingDocumentId != Merge.SurvivingDocumentId || review.RemovedDocumentId != Merge.RemovedDocumentId ||
                review.Description != Merge.Description || !review.Warnings.SequenceEqual(Merge.Warnings))
                throw new ArgumentException("Uncaptured merge choice.");
        }
    }
    /// <summary>Private document descriptions and metadata never enter accidental logs.</summary>
    public override string ToString() => nameof(NativeArchiveMutationRequest);
}

/// <summary>Original provider response plus independently read postconditions; no physical cleanup or full external inventory claim.</summary>
public sealed record NativeArchiveMutationReceipt(NativeArchiveMutationRequest Request, DocumentMergeFacts? Remaining)
{
    /// <summary>Checks the source branch, exact surviving identity and observed content without inventing server-owned transfer rows.</summary>
    public void Validate()
    {
        Request.Validate(); Remaining?.Validate();
        if (Request.Kind == NativeArchiveMutationKind.Merge)
        {
            if (Remaining is null || Remaining.Properties.DocumentId != Request.Merge!.SurvivingDocumentId ||
                Remaining.Properties.ActorId != Request.First.Properties.ActorId)
                throw new InvalidDataException("Missing merge survivor receipt.");
            var survivor = Request.First.Properties.DocumentId == Request.Merge.SurvivingDocumentId ? Request.First : Request.Second!;
            if (Remaining.Origin != survivor.Origin || survivor.Images.Any(image => !Remaining.Images.Any(current => current.ImageId == image.ImageId)))
                throw new InvalidDataException("Merge survivor content mismatch.");
            if (Request.First.Images.Concat(Request.Second!.Images).Any(image => !Remaining.Images.Any(current => current.ImageId == image.ImageId)))
                throw new InvalidDataException("Captured merge image inventory is incomplete.");
        }
        else if (Request.DeletesWholeDocument)
        { if (Remaining is not null) throw new InvalidDataException("Document remains after deletion reply."); }
        else if (Remaining is null || Remaining.Origin != Request.First.Origin || Remaining.Properties.DocumentId != Request.First.Properties.DocumentId ||
            Remaining.Properties.ActorId != Request.First.Properties.ActorId || Remaining.Properties.HasElectronicData ||
            !Remaining.Images.SequenceEqual(Request.First.Images) || Remaining.MainImageId != Request.First.MainImageId)
            throw new InvalidDataException("Electronic-data deletion postcondition mismatch.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(NativeArchiveMutationReceipt);
}

/// <summary>Closed original-boundary observations; Unknown never permits automatic mutation replay.</summary>
public enum NativeArchiveMutationOutcome
{
    /// <summary>Refused before any mutation dispatch.</summary>
    Rejected,
    /// <summary>Original server normal response and retained observable postconditions; external transfer inventory is server-owned.</summary>
    ServerConfirmed,
    /// <summary>At least one original effect may have committed; only exact historical recovery is allowed.</summary>
    Unknown
}

/// <summary>One observation of the captured operation, distinct from electronic-form navigation or Save receipts.</summary>
public sealed record NativeArchiveMutationResult(Guid OperationId, NativeArchiveMutationOutcome Outcome,
    DocumentSaveIssue Issue, NativeArchiveMutationReceipt? Receipt = null);

/// <summary>Source-compatible bounded SQL adapter; owns no physical files or retry.</summary>
public interface INativeArchiveMutationRepository
{
    /// <summary>Full authorized captured-scope facts, null after disappearance or revocation.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Read-only full-baseline and original dependency/history guards; not atomic SQL CAS.</summary>
    Task<DocumentSaveIssue> CheckAsync(NativeArchiveMutationRequest request, CancellationToken token);
    /// <summary>Runs the original selected branch once; failures may follow partial commits.</summary>
    Task ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token);
}

/// <summary>Opaque current-user protected intent/receipt in the existing filesystem journal.</summary>
public sealed record NativeArchiveMutationEntry(Guid OperationId, long Revision, int ActorId, int DocumentId,
    NativeArchiveMutationKind Kind, string Fingerprint, string ProtectedState, string Phase, string RecordKind = "NativeArchiveMutation.v1")
{
    /// <summary>Validates bounded private record shape; application validates encrypted identity separately.</summary>
    public void Validate()
    {
        if (OperationId == Guid.Empty || Revision < 0 || ActorId <= 0 || DocumentId <= 0 || !Enum.IsDefined(Kind) ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(char.IsAsciiHexDigit) ||
            ProtectedState is null || !DocumentSaveAcquisitionCorrelation.ValidEnvelope(ProtectedState) ||
            Phase is not ("Accepted" or "DispatchIntent" or "Confirmed" or "Aborted") || RecordKind != "NativeArchiveMutation.v1")
            throw new InvalidDataException("Invalid native mutation journal record.");
    }
    /// <inheritdoc />
    public override string ToString() => nameof(NativeArchiveMutationEntry);
}

/// <summary>Additional typed records over the existing private worker journal; no new directory/protocol/lease.</summary>
public interface INativeArchiveMutationJournal
{
    /// <summary>Reads the exact original mutation record.</summary>
    Task<NativeArchiveMutationEntry?> ReadMutationAsync(Guid operationId, CancellationToken token);
    /// <summary>Conditionally persists one monotonic phase before dispatch or after independently observed response.</summary>
    Task WriteMutationAsync(NativeArchiveMutationEntry entry, long? expectedRevision, CancellationToken token);
}

/// <summary>Finite native mutation and exact historical recovery contract, independent of shared shell composition.</summary>
public interface INativeArchiveMutationWorkflow
{
    /// <summary>Reads the actor-bound encrypted original capture after restart; grants historical recovery only, never new write authority.</summary>
    Task<NativeArchiveMutationRequest?> ReadRetainedRequestAsync(Guid operationId, CancellationToken token);
    /// <summary>Reads full current authority through the captured document scope.</summary>
    Task<DocumentMergeFacts?> ReadAsync(DocumentReadContext origin, int documentId, CancellationToken token);
    /// <summary>Submits a confirmed immutable target once; uncertain history is never replayed.</summary>
    Task<NativeArchiveMutationResult> ExecuteAsync(NativeArchiveMutationRequest request, CancellationToken token);
    /// <summary>Reads the exact retained historical request/result without effects.</summary>
    Task<NativeArchiveMutationResult?> RecoverAsync(Guid operationId, CancellationToken token);
}
