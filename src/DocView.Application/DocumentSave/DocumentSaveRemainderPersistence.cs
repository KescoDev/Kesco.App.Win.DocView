using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Immutable remainder recovery capture; it cannot reconstruct or replay the original user save.</summary>
/// <remarks>First contains only the scalar expected coordinator shape and selected artifact; Source holds
/// the private original baseline needed for review. Technical adapters bind the actual native actor or
/// simulator catalog. No UI draft, link/fax mutation request, path, pixels or SQL contract.</remarks>
public sealed record DocumentSaveRemainderPersistenceCapture(Guid RetentionOperationId,
    DocumentSaveJournalEntry First, EditingDocumentSaveSource Source, DocumentSaveArtifact Remainder)
{
    /// <summary>Validates finite source/first/companion shape and matching backend before any durable file or mapping is created.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(First); ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Remainder);
        DocumentSaveJournalRules.Validate(First); Remainder.Validate();
        if (RetentionOperationId == Guid.Empty || RetentionOperationId == First.OperationId ||
            First.Backend is not (DocumentSaveBackend.SimulatorArchive or DocumentSaveBackend.NativeArchive) ||
            First.Phase != DocumentSavePhase.Prepared || First.Artifact is null || First.StageToken is not null || First.Identities is not null ||
            First.Completed != DocumentSaveRequiredSteps.None || First.Mode is not (DocumentSaveMode.NewDocument or DocumentSaveMode.NewImage or DocumentSaveMode.PrintedForm) ||
            First.Artifact.Token == Remainder.Token || Source.DraftId == Guid.Empty || Source.GraphRevision < 0 ||
            Source.Baseline is not { Image: not null, Properties: not null } baseline ||
            (First.Backend == DocumentSaveBackend.SimulatorArchive
                ? baseline.Origin is not SimulatorDocumentContext context || context.ActorId != First.ActorId
                : baseline.Origin is SimulatorDocumentContext) ||
            baseline.Origin is null || baseline.Properties.ActorId != First.ActorId || baseline.Image.ImageId <= 0 ||
            baseline.Image.DocumentId <= 0 || baseline.Image.DocumentId != baseline.Properties.DocumentId ||
            baseline.Image.Pages is <= 0 or > DocumentEditingState.MaximumPages || baseline.Image.Bytes <= 0 || baseline.Image.Format is not ("PDF" or "TIF") ||
            First.Artifact.Format != Remainder.Format || (long)First.Artifact.Pages + Remainder.Pages > DocumentEditingState.MaximumPages)
            throw new ArgumentException("Invalid durable remainder capture.");
    }
    /// <summary>Excludes source metadata and private file fingerprints from accidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderPersistenceCapture);
}

/// <summary>Durable companion-file lifecycle, separate from saved-document completion and temporary provider ownership.</summary>
public enum DocumentSaveRemainderPersistenceState
{
    /// <summary>Exact mapping exists before copy; an incomplete/lost response requires readonly verification.</summary>
    Intent,
    /// <summary>Independently verified sealed companion survives temporary-provider disposal.</summary>
    Sealed,
    /// <summary>Application confirmed an explicit cleanup disposition before exact owned file deletion.</summary>
    ReleaseRequested,
    /// <summary>Companion cleanup completed; historical mapping remains, without permission to delete any source/canonical file.</summary>
    Released
}

/// <summary>Durably pinned second identity/source/artifact; restart may reconcile it but can never resubmit it.</summary>
public sealed record DocumentSaveRemainderSecondCapture(Guid OperationId, DocumentSaveArtifact Artifact, DocumentEditingAccess Baseline)
{
    /// <summary>Original native full-RPC facts, retained for exact recovery without granting replay.</summary>
    public NativeRemainderParameters? NativeParameters { get; init; }
    /// <summary>Backend follows the real captured namespace; native never impersonates a simulator.</summary>
    public DocumentSaveBackend Backend => Baseline.Origin is SimulatorDocumentContext ? DocumentSaveBackend.SimulatorArchive : DocumentSaveBackend.NativeArchive;
    /// <summary>Actual coordinator rejection observed before acceptance; missing journal or guessed absence cannot populate it.</summary>
    public DocumentSaveResult? PreAdmissionRejection { get; init; }
    /// <summary>Checks a distinct replacement barrier against immutable first-source/content facts; renewed lease tokens are allowed.</summary>
    /// <remarks>Document requisites may have changed after first completion and need fresh review. The original
    /// image revision, namespace and remainder content cannot change. This validation grants no submit authority.</remarks>
    public void Validate(DocumentSaveRemainderPersistenceCapture capture)
    {
        ArgumentNullException.ThrowIfNull(capture); capture.Validate();
        ArgumentNullException.ThrowIfNull(Artifact); ArgumentNullException.ThrowIfNull(Baseline);
        Artifact.Validate();
        if (Backend == DocumentSaveBackend.SimulatorArchive ? NativeParameters is not null :
            NativeParameters is not { CapturedLocalDate.Kind: not DateTimeKind.Utc, CapturedLocalDate.Year: >= 1753 })
            throw new ArgumentException("Invalid native second-save facts.");
        if (OperationId == Guid.Empty || OperationId == capture.First.OperationId || OperationId == capture.RetentionOperationId ||
            Baseline.Origin != capture.Source.Baseline.Origin || Baseline.Image != capture.Source.Baseline.Image ||
            Baseline.Properties is null || Baseline.Properties.ActorId != capture.First.ActorId ||
            Baseline.Properties.DocumentId != Baseline.Image.DocumentId || Baseline.Properties.AllowedFields != DocumentPropertyFields.All ||
            Artifact.Format != capture.Remainder.Format || Artifact.Pages != capture.Remainder.Pages || Artifact.Bytes != capture.Remainder.Bytes ||
            !string.Equals(Artifact.Sha256, capture.Remainder.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid durable stand second-save capture.");
        if (PreAdmissionRejection is { } rejection) ValidateRejection(rejection);
    }
    /// <summary>Requires the exact closed no-dispatch coordinator response, without granting new submit or cleanup authority by shape alone.</summary>
    public void ValidateRejection(DocumentSaveResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.OperationId != OperationId || result.Backend != Backend ||
            result.Outcome != DocumentSaveOutcome.Rejected || result.Phase != DocumentSavePhase.Accepted ||
            result.Identities is not null || result.Required != DocumentSaveRequiredSteps.PropertiesAndPersons ||
            result.Completed != DocumentSaveRequiredSteps.None || result.Issue == DocumentSaveIssue.None || !Enum.IsDefined(result.Issue) ||
            result.FollowUpIssues.IsDefault || !result.FollowUpIssues.IsEmpty)
            throw new ArgumentException("Invalid second pre-admission rejection observation.");
    }
    /// <summary>Excludes private source/artifact metadata from incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderSecondCapture);
}

/// <summary>Observed private remainder state, including a second barrier even if its coordinator journal response was lost.</summary>
public sealed record DocumentSaveRemainderPersistenceRecord(DocumentSaveRemainderPersistenceCapture Capture,
    DocumentSaveRemainderPersistenceState State, DocumentSaveRemainderSecondCapture? Second = null)
{
    /// <summary>Excludes private recovery/source metadata from incidental diagnostics.</summary>
    public override string ToString() => nameof(DocumentSaveRemainderPersistenceRecord);
}

/// <summary>Private companion mapping/file adapter; no native/local overwrite, source cleanup or SQL schema change.</summary>
/// <remarks>The Application decision owner calls these asynchronous APIs under its bounded queue/deadline.
/// Implementation owns isolated worker tasks, namespace/actor/ACL checks and conditional durable mapping.
/// Retain records intent before copy, then independently verifies before Sealed. Failures retain evidence;
/// no automatic copy/dispatch retry. Returned recovery records are observations, never first/second replay.
/// Opening transfers a new temporary lease, registered by the caller before validation. Release touches only
/// the exact companion after Application confirms first/second disposition; canonical/source files stay intact.</remarks>
public interface IDocumentSaveRemainderPersistence
{
    /// <summary>Durably retains the exact new companion; already sealed identity can be observed but not recopied.</summary>
    Task RetainAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Reads the bounded private pending mappings, without preparing files or replaying a save.</summary>
    Task<ImmutableArray<DocumentSaveRemainderPersistenceRecord>> ReadPendingAsync(CancellationToken token);
    /// <summary>Verifies one exact owned mapping/file, including an acknowledgment lost during sealing.</summary>
    Task<DocumentSaveRemainderPersistenceRecord> VerifyAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Copies a verified companion to a new independently owned working lease; caller must retain then dispose it.</summary>
    Task<IEditingArtifactLease> OpenAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
    /// <summary>Pins the exact second barrier before submit; existing/changed identity never becomes a new write authority.</summary>
    Task PinSecondAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second, CancellationToken token);
    /// <summary>Persists an actual pre-admission coordinator rejection only after private operation absence; never infers it from a missing journal.</summary>
    Task ObserveSecondRejectionAsync(DocumentSaveRemainderPersistenceCapture capture, DocumentSaveRemainderSecondCapture second,
        DocumentSaveResult rejection, CancellationToken token);
    /// <summary>Records explicit cleanup disposition then deletes only the proven owned companion, preserving historical evidence.</summary>
    Task ReleaseAsync(DocumentSaveRemainderPersistenceCapture capture, CancellationToken token);
}
