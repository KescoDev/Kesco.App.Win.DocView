using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Current explicitly reviewable target for an original pending link; no new link identity is authorized.</summary>
public sealed record DocumentSaveCompletionLink(DocumentPropertySnapshot Target, CatalogLinkDirection Direction,
    int? FieldId, bool AlreadyPresent)
{
    /// <summary>Keeps personal/document requisites out of incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionLink);
}

/// <summary>Non-executable review of one saved file and its original still-required completion actions.</summary>
/// <remarks>Used by recovery presentation. Revision is adapter-owned whole-state evidence, not a native SQL
/// version or idempotency key. No source lease, filename, page graph or dispatch request is included.</remarks>
public sealed record DocumentSaveCompletionReview(Guid OperationId, DocumentReadContext Origin, long Revision,
    DocumentSaveProbe Content, DocumentSaveRequiredSteps Required, DocumentSaveMode Mode, Guid StageToken, DocumentPropertyDraft OriginalProperties,
    ImmutableArray<DocumentSaveCompletionLink> Links, DocumentSaveFax? Fax)
{
    /// <summary>Current explicit confirmations needed before missing person changes; never inherited from a lost request.</summary>
    public ImmutableArray<DocumentPropertyIssue> RequiredConfirmations { get; init; } = [];
    /// <summary>Only absent confirmed groups may be submitted by explicit approval.</summary>
    public DocumentSaveRequiredSteps Missing => Required & ~Content.Completed;
    /// <summary>Checks closed review shape; adapter must independently verify actual authority and all revisions.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Origin); ArgumentNullException.ThrowIfNull(Content);
        ArgumentNullException.ThrowIfNull(OriginalProperties); Content.Identities.Validate(); Content.Artifact.Validate();
        const DocumentSaveRequiredSteps all = DocumentSaveRequiredSteps.PropertiesAndPersons | DocumentSaveRequiredSteps.Links |
            DocumentSaveRequiredSteps.FaxAssociation;
        if (OperationId == Guid.Empty || StageToken == Guid.Empty || !Enum.IsDefined(Mode) || Revision <= 0 || !Content.ContentConfirmed || Content.ArchiveId <= 0 ||
            Content.Properties is null || Content.Image is null || Content.Properties.DocumentId != Content.Identities.DocumentId ||
            Content.Image.ImageId != Content.Identities.ImageId || Content.Image.DocumentId != Content.Identities.DocumentId ||
            Required == DocumentSaveRequiredSteps.None || (Required & ~all) != 0 || (Content.Completed & ~Required) != 0 ||
            (Content.Backend == DocumentSaveBackend.SimulatorArchive) != (Origin is SimulatorDocumentContext) ||
            !Enum.IsDefined(Content.Backend) || OriginalProperties.Values is null || OriginalProperties.EditablePersonIds.IsDefault ||
            OriginalProperties.EditablePersonIds.Length > 1024 || Links.IsDefault || Links.Length > 1024 ||
            Links.Any(value => value is null || value.Target is null || value.Target.DocumentId <= 0 ||
                value.Target.DocumentId == Content.Identities.DocumentId || value.FieldId is <= 0 ||
                value.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results)) ||
            Links.Select(value => (value.Target.DocumentId, value.Direction, value.FieldId)).Distinct().Count() != Links.Length ||
            Links.IsEmpty != ((Required & DocumentSaveRequiredSteps.Links) == 0) ||
            (Fax is null) != ((Required & DocumentSaveRequiredSteps.FaxAssociation) == 0) || Fax is { FaxId: <= 0 })
            throw new ArgumentException("Invalid completion review.");
        if (RequiredConfirmations.IsDefault || RequiredConfirmations.Any(value => value != DocumentPropertyIssue.CountryMismatch) ||
            RequiredConfirmations.Distinct().Count() != RequiredConfirmations.Length)
            throw new ArgumentException("Invalid completion confirmations.");
    }
    /// <summary>Does not expose document properties or integrity fingerprints to logging.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionReview);
}

/// <summary>Explicit user approval of exact current review; fresh identity fences this one missing-group attempt.</summary>
public sealed record DocumentSaveCompletionApproval(Guid AttemptId, DocumentSaveCompletionReview Review,
    ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    /// <summary>Validates shape only; provider must match the entire actual reviewed state immediately before effects.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Review); Review.Validate();
        if (AttemptId == Guid.Empty || AttemptId == Review.OperationId || Review.Missing == DocumentSaveRequiredSteps.None ||
            Confirmations.IsDefault || Confirmations.Length > 32 || Confirmations.Any(value => value != DocumentPropertyIssue.CountryMismatch) ||
            Confirmations.Distinct().Count() != Confirmations.Length || Review.RequiredConfirmations.Any(value => !Confirmations.Contains(value)))
            throw new ArgumentException("Invalid completion approval.");
    }
    /// <summary>Keeps approved values out of incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveCompletionApproval);
}

/// <summary>Optional explicitly reviewed completion capability; native server adapters do not implement this port.</summary>
/// <remarks>Caller owns awaited tasks/cancellation. Stand adapter serializes under its existing finite queue/gate.
/// Recovery never calls ContinueAsync. No content save, source cleanup or optional action belongs to this port.</remarks>
public interface IDocumentSaveCompletionContinuation
{
    /// <summary>Independently verifies exact journal-owned content and current completion/target facts, without writes.</summary>
    Task<DocumentSaveCompletionReview> ReadCompletionAsync(DocumentSaveJournalEntry entry, CancellationToken token);
    /// <summary>Fences one explicit attempt before performing only missing groups; partial exception preserves observed mask.</summary>
    Task<DocumentSaveRequiredSteps> ContinueCompletionAsync(DocumentSaveCompletionApproval approval, CancellationToken token);
}
