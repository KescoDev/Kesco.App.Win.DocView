using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Captured file-save source; implementations hold its exact read origin and immutable baseline.</summary>
public abstract record DocumentSaveSource;
/// <summary>B12 draft/revision capture; the save preparer must reserve its owner, not fetch a later graph.</summary>
public sealed record EditingDocumentSaveSource(Guid DraftId, long GraphRevision, DocumentEditingAccess Baseline) : DocumentSaveSource;
/// <summary>Explicit registered client file; choosing it grants no archive authority or permission to delete it.</summary>
public sealed record LocalDocumentSaveSource(EditingImportSelection Selection) : DocumentSaveSource;

/// <summary>Borrowed immutable remainder artifact for a distinct explicitly reviewed second save.</summary>
/// <remarks>Only the actual remainder owner can lend the file to its pinned request. These scalar fields
/// grant no lease, dispatch, source cleanup or checkpoint authority. Native uses its separate full legacy RPC.</remarks>
public sealed record PreparedRemainderDocumentSaveSource(Guid FirstOperationId, DocumentSaveArtifact Artifact,
    DocumentEditingAccess Baseline) : DocumentSaveSource
{
    /// <summary>Captured original main flag and local timestamp for the distinct legacy full remainder RPC.</summary>
    public NativeRemainderParameters? NativeParameters { get; init; }
    /// <summary>Keeps source metadata and integrity fingerprints out of incidental diagnostics.</summary>
    public override string ToString() => nameof(PreparedRemainderDocumentSaveSource);
}

/// <summary>Legacy remainder wire facts; local time intentionally preserves the original time of day.</summary>
public sealed record NativeRemainderParameters(bool IsMain, DateTime CapturedLocalDate);

/// <summary>Explicit observed main pointer, including a genuinely absent pointer.</summary>
public sealed record DocumentSaveExpectedMain(int? ImageId);

/// <summary>Confirmed identities for idempotent RAM invalidation, separate from draft checkpoint or metadata completion.</summary>
public sealed record DocumentSaveContentChange(Guid OperationId, DocumentSaveBackend Backend, DocumentSaveMode Mode,
    DocumentSaveIdentities Identities, ImmutableArray<int> ReplacedPrintedImageIds);

/// <summary>Awaited finite RAM-only invalidation after physical confirmation, including partial completion.</summary>
/// <remarks>No SQL, dispatch, dirty-state mutation or source cleanup. Must be idempotent: explicit readonly recovery
/// repeats notification after failure or restart, including durable Completed receipts whose stage is already released.</remarks>
public interface IDocumentSaveContentObserver
{
    /// <summary>Invalidates affected source/view/thumbnail snapshots without checkpointing an editor.</summary>
    Task InvalidateAsync(DocumentSaveContentChange change, CancellationToken token);
}

/// <summary>Exact in-memory editor completion after durable save completion, separate from RAM invalidation.</summary>
/// <remarks>The owner must require its actual preparation ticket, native exact replacement, full-page selection,
/// exact artifact and source revision plus fresh authorized canonical access. It independently rereads its trusted
/// journal and matches the actual Completed record; scalar arguments alone grant no adoption authority. Missing/consumed tickets are no-ops.
/// Recovery may repeat this hook; it never reconstructs source authority or clears later dirty edits.</remarks>
public interface IDocumentSaveEditorCompletion
{
    /// <summary>Adopts only the ticket's saved revision before preparation ownership is released.</summary>
    Task CompleteAsync(DocumentSaveJournalEntry completed, CancellationToken token);
}

/// <summary>Whole prior printed-form image set captured at review, including main-image identity.</summary>
public sealed record PrintedReplacementInventory(int? MainImageId, ImmutableArray<DocumentImageMetadata> Images);

/// <summary>Neutral captured source-baseline mapping for save admission/allocation, without reopening an editor or granting file access.</summary>
public static class DocumentSaveSources
{
    /// <summary>Returns the original registered acquisition for raw or shared edited fax input, never a saved archive baseline.</summary>
    public static AcquiredFaxDocumentSaveSource? CapturedAcquisition(this DocumentSaveSource source) => source switch
    {
        AcquiredFaxDocumentSaveSource acquisition => acquisition,
        EditedAcquiredFaxDocumentSaveSource edited => edited.Acquisition,
        _ => null
    };
    /// <summary>Returns the already captured editing facts for shared or prepared-remainder sources; picker input has none.</summary>
    public static DocumentEditingAccess? CapturedEditingBaseline(this DocumentSaveSource source) => source switch
    {
        EditingDocumentSaveSource editing => editing.Baseline,
        PreparedRemainderDocumentSaveSource prepared => prepared.Baseline,
        _ => null
    };
}

/// <summary>Captured direct-link target to finalize with the saved identity; no synthetic source document ID.</summary>
public sealed record DocumentSaveLink(DocumentLinkScope Target, DocumentPropertySnapshot Baseline,
    CatalogLinkDirection Direction, int? FieldId);
/// <summary>Captured acquisition fax identity, distinct from image identity and physical source ownership.</summary>
public sealed record DocumentSaveFax(int FaxId, bool Incoming);

/// <summary>Immutable accepted user action; the operation ID identifies local recovery, not server idempotency.</summary>
/// <remarks>PII in Properties stays in the owned draft and never enters the recovery journal or operational log.
/// The root owns the task; preparation obtains a source lease for the exact captured revision.</remarks>
public sealed record DocumentSaveRequest(Guid OperationId, int ActorId, DocumentReadContext? DestinationOrigin,
    DocumentPropertySnapshot? DestinationBaseline,
    DocumentSaveSource Source, DocumentSaveIntent Intent, DocumentSaveSelection Selection, ImmutableArray<DocumentSaveLink> Links,
    DocumentSaveFax? Fax, ImmutableArray<DocumentPropertyIssue> Confirmations)
{
    /// <summary>Explicit replacement review; absent inventory grants only a new printed-form insert.</summary>
    public PrintedReplacementInventory? PrintedReplacementInventory { get; init; }
    /// <summary>Optional exact acquisition digest persisted in the existing journal before dispatch; not a permission token.</summary>
    public string? AcquisitionFingerprint { get; init; }
    /// <summary>Optional bounded protected capture for original-owner restart; never plaintext source names or contents.</summary>
    public string? AcquisitionRecoveryEnvelope { get; init; }
    /// <summary>Explicit captured post-save choices; absent capture never launches guessed optional actions.</summary>
    public DocumentSavePostSaveOptions? PostSave { get; init; }

    /// <summary>Known required completion; an optional UI follow-up can never remove these obligations.</summary>
    public DocumentSaveRequiredSteps Required => DocumentSaveRequiredSteps.PropertiesAndPersons |
        (Links.IsEmpty ? DocumentSaveRequiredSteps.None : DocumentSaveRequiredSteps.Links) |
        (Fax is null ? DocumentSaveRequiredSteps.None : DocumentSaveRequiredSteps.FaxAssociation);

    /// <summary>Rejects malformed or mixed-origin identities before queue admission without IO.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Source); ArgumentNullException.ThrowIfNull(Intent); Intent.Validate();
        if (!DocumentSaveAcquisitionCorrelation.Valid(AcquisitionFingerprint)) throw new ArgumentException("Invalid acquisition correlation.");
        if (!DocumentSaveAcquisitionCorrelation.ValidEnvelope(AcquisitionRecoveryEnvelope) || AcquisitionRecoveryEnvelope is not null && AcquisitionFingerprint is null)
            throw new ArgumentException("Invalid protected acquisition capture.");
        ArgumentNullException.ThrowIfNull(Selection); Selection.Validate();
        PostSave?.Validate();
        if (PrintedReplacementInventory is { } prior &&
            (Intent.Mode != DocumentSaveMode.PrintedForm || prior.Images.IsDefaultOrEmpty || prior.Images.Length > 10000 ||
             prior.MainImageId is <= 0 || prior.Images.Any(image => image is null || image.ImageId <= 0 ||
                 image.DocumentId != Intent.DocumentId || image.PrintedFormId != Intent.PrintedFormId) ||
             prior.Images.Select(image => image.ImageId).Distinct().Count() != prior.Images.Length))
            throw new ArgumentException("Invalid printed replacement inventory.");
        if (Selection.RetainPageRemainder && (Source is not EditingDocumentSaveSource ||
            Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage))
            throw new ArgumentException("This save route cannot own a page remainder.");
        if (OperationId == Guid.Empty || ActorId <= 0 || Links.IsDefault || Links.Length > 1024 ||
            Links.Any(x => x is null || x.Target is null || x.Target.Origin is null || x.Target.DocumentId <= 0 ||
                x.Baseline is null || x.Baseline.DocumentId != x.Target.DocumentId || x.Baseline.ActorId != ActorId ||
                x.Direction is not (CatalogLinkDirection.Bases or CatalogLinkDirection.Results) || x.FieldId is <= 0) ||
            Links.Distinct().Count() != Links.Length || Confirmations.IsDefault ||
            Confirmations.Any(x => !Enum.IsDefined(x)) || Fax is { FaxId: <= 0 } ||
            (Intent.DocumentId is not null ? DestinationOrigin is null || DestinationBaseline is null ||
                DestinationBaseline.DocumentId != Intent.DocumentId || DestinationBaseline.ActorId != ActorId : DestinationBaseline is not null))
            throw new ArgumentException("Invalid captured save request.");
        if (PostSave is { ReturnToSource: true } && !Links.IsEmpty)
            throw new ArgumentException("The source-only continuation does not dispatch desktop links.");
        switch (Source)
        {
            case AcquiredFaxDocumentSaveSource acquisition:
                acquisition.Validate();
                if (acquisition.SourceId == OperationId || acquisition.Capture.Facts.ActorId != ActorId ||
                    acquisition.Capture.Facts.Fax != Fax ||
                    acquisition.Capture.Facts.Origin is SimulatorDocumentContext && acquisition.Capture.Facts.Origin != DestinationOrigin ||
                    acquisition.Capture.Facts.Origin is not SimulatorDocumentContext && DestinationOrigin is SimulatorDocumentContext ||
                    Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage ||
                    !Selection.EditingPages.IsEmpty)
                    throw new ArgumentException("Invalid acquired-fax source binding.");
                break;
            case EditedAcquiredFaxDocumentSaveSource editedFax:
                editedFax.Validate();
                var originalFax = editedFax.Acquisition;
                if (originalFax.SourceId == OperationId || editedFax.DraftId == OperationId ||
                    originalFax.Capture.Facts.ActorId != ActorId || originalFax.Capture.Facts.Fax != Fax ||
                    originalFax.Capture.Facts.Origin is SimulatorDocumentContext && originalFax.Capture.Facts.Origin != DestinationOrigin ||
                    originalFax.Capture.Facts.Origin is not SimulatorDocumentContext && DestinationOrigin is SimulatorDocumentContext ||
                    Intent.Mode is DocumentSaveMode.ReplaceImage or DocumentSaveMode.CopyImage ||
                    !Selection.ClientPageIndices.IsEmpty || !Selection.EditingPages.IsEmpty || Selection.Fragment is not null || Selection.RetainPageRemainder)
                    throw new ArgumentException("Edited fax requires exact SaveAll acquisition binding.");
                break;
            case EditingDocumentSaveSource edit when edit.DraftId != Guid.Empty && edit.GraphRevision >= 0 &&
                edit.Baseline is not null && edit.Baseline.Properties.ActorId == ActorId:
                if (!Selection.ClientPageIndices.IsEmpty) throw new ArgumentException("An editing source requires stable page identities.");
                if (Intent.Mode == DocumentSaveMode.ReplaceImage &&
                    (edit.Baseline.Image.ImageId != Intent.ImageId || edit.Baseline.Image.DocumentId != Intent.DocumentId))
                    throw new ArgumentException("Replacement must target its captured source.");
                break;
            case LocalDocumentSaveSource local when local.Selection is { Id: var id } && id != Guid.Empty:
                if (!Selection.EditingPages.IsEmpty) throw new ArgumentException("A client source requires inspected source indices.");
                if (Intent.Mode == DocumentSaveMode.ReplaceImage) throw new ArgumentException("Replacement needs a full captured archive baseline.");
                break;
            case PreparedRemainderDocumentSaveSource prepared when prepared.FirstOperationId != Guid.Empty &&
                prepared.FirstOperationId != OperationId && prepared.Baseline is { Origin: not null, Image: not null, Properties: not null } baseline:
                ArgumentNullException.ThrowIfNull(prepared.Artifact);
                prepared.Artifact.Validate();
                if (baseline.Origin is SimulatorDocumentContext ? prepared.NativeParameters is not null :
                    prepared.NativeParameters is not { CapturedLocalDate.Kind: not DateTimeKind.Utc, CapturedLocalDate.Year: >= 1753 })
                    throw new ArgumentException("Invalid remainder protocol facts.");
                if (Intent.Mode != DocumentSaveMode.ReplaceImage || DestinationOrigin != baseline.Origin ||
                    baseline.Properties.ActorId != ActorId || baseline.Image.DocumentId != Intent.DocumentId ||
                    baseline.Image.ImageId != Intent.ImageId || baseline.Properties.DocumentId != baseline.Image.DocumentId ||
                    DestinationBaseline is null || !baseline.Properties.HasSameRevision(DestinationBaseline) ||
                    Selection.Format != prepared.Artifact.Format || !Selection.EditingPages.IsEmpty || !Selection.ClientPageIndices.IsEmpty ||
                    Selection.Options is not null || Selection.Fragment is not null || !Links.IsEmpty || Fax is not null || PostSave is not null)
                    throw new ArgumentException("Invalid stand remainder replacement binding.");
                break;
            default: throw new ArgumentException("Invalid captured save source.");
        }
    }
}

/// <summary>Current server capability and source review; no preflight grants atomic replacement on its own.</summary>
public sealed record DocumentSaveAdmission(DocumentSaveIssue Issue, bool ServerFileAvailable, bool AtomicReplacementAvailable,
    ImmutableArray<DocumentPropertyIssue> RequiredConfirmations, DocumentSaveBackend Backend)
{
    /// <summary>Explicit legacy overwrite capability; fresh client checks are not server atomic CAS.</summary>
    public bool LegacyNonAtomicReplacementAvailable { get; init; }
    /// <summary>Fresh native replacement observation, compared again before dispatch and during content confirmation.</summary>
    public DocumentSaveExpectedMain? ReplacementMain { get; init; }
    /// <summary>Checks the explicit capabilities and confirmations for exactly the reviewed immutable request.</summary>
    public DocumentSaveIssue Check(DocumentSaveRequest request)
    {
        if (!Enum.IsDefined(Issue) || !Enum.IsDefined(Backend) || RequiredConfirmations.IsDefault || RequiredConfirmations.Any(x => !Enum.IsDefined(x)))
            throw new InvalidDataException("Invalid save admission.");
        if (Issue != DocumentSaveIssue.None) return Issue;
        if (!ServerFileAvailable || (request.Intent.Mode == DocumentSaveMode.ReplaceImage || request.PrintedReplacementInventory is not null) &&
            !AtomicReplacementAvailable && !(Backend == DocumentSaveBackend.NativeArchive && LegacyNonAtomicReplacementAvailable))
            return DocumentSaveIssue.CapabilityUnavailable;
        return RequiredConfirmations.All(request.Confirmations.Contains) ? DocumentSaveIssue.None : DocumentSaveIssue.ReviewRequired;
    }
}

/// <summary>Current rights, type/person/country/Similar/fax facts and whole source/destination revision checks.</summary>
/// <remarks>Called before preparation and immediately before dispatch. DIV-121 requires explicit accepted
/// confirmations; preflight is not a substitute for source-compatible server CAS. Adapter has a finite deadline.</remarks>
public interface IDocumentSaveAdmission
{
    /// <summary>Reads exact current facts for this request; no staging, schema mutation or file dispatch.</summary>
    Task<DocumentSaveAdmission> CheckAsync(DocumentSaveRequest request, CancellationToken token);
}

/// <summary>Prepares/reopens a captured source to PDF/TIFF and retains its exact immutable working lease.</summary>
/// <remarks>Borrowed B12 source owner remains reserved for this request. Success returns opaque inspected metadata;
/// partial cleanup and bounded native worker ownership belong to the adapter. Never clears dirty state.</remarks>
public interface IDocumentSavePreparation
{
    /// <summary>Returns independently inspected output for the exact captured graph/client selection.</summary>
    Task<DocumentSaveArtifact> PrepareAsync(DocumentSaveRequest request, CancellationToken token);
    /// <summary>Releases only this operation's preparation ownership after no dispatch or confirmed completion.</summary>
    Task ReleaseAsync(Guid operationId, CancellationToken token);
}

/// <summary>Closed archive Temp lease; staging registers its operation ownership before creating physical files.</summary>
public sealed record DocumentSaveStage(Guid Token, int ArchiveId, DocumentSaveArtifact Artifact);

/// <summary>Read-only physical proof that an exact independently owned stage survives temporary preparation shutdown.</summary>
/// <remarks>The explicit stand staging adapter implements this for the shutdown handoff. Verification
/// must check sealed durable ownership/content and captured token without copying, dispatching or cleanup.
/// Caller owns the finite cancellable task. Implementing this grants no native save or DB authority.</remarks>
public interface IDocumentSaveStageVerifier
{
    /// <summary>Rejects missing, altered or mismatched durable stage evidence before any temporary lease is released.</summary>
    Task VerifyAsync(Guid operationId, DocumentSaveStage stage, CancellationToken token);
}

/// <summary>Exclusive archive staging without arbitrary paths in Application or guesses during cleanup.</summary>
/// <remarks>Root comes from the trusted archive catalog. Stage copies with bounded buffers, verifies bytes/hash,
/// closes streams before return and durably registers ownership. Unknown dispatch retains staged/prepared files.
/// Production/native and explicit test archive adapters remain separate; no timer is required.</remarks>
public interface IDocumentSaveStaging
{
    /// <summary>Returns a sealed owned stage in the requested archive; never a live stream or suffix-only proof.</summary>
    Task<DocumentSaveStage> StageAsync(Guid operationId, int archiveId, DocumentSaveArtifact artifact, CancellationToken token);
    /// <summary>Deletes only this operation's stage after pre-dispatch abort or confirmed required completion.</summary>
    Task ReleaseAsync(Guid operationId, CancellationToken token);
}

/// <summary>Small non-PII recovery record; it deliberately cannot replay a user request after restart.</summary>
/// <remarks>Journal contains exact IDs, opaque tokens, scalar integrity facts and phase. It does not store property
/// values, persons, descriptions, source paths, raw provider errors or document content. DispatchIntent is a
/// one-way barrier: restart probes only, never resends. Revision protects conditional durable updates.</remarks>
public sealed record DocumentSaveJournalEntry(Guid OperationId, long Revision, int ActorId, DocumentSaveMode Mode,
    int ArchiveId, int? TargetDocumentId, int? TargetImageId, DocumentSavePhase Phase,
    DocumentSaveArtifact? Artifact, Guid? StageToken, DocumentSaveIdentities? Identities,
    DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed)
{
    /// <summary>Non-PII prior printed IDs whose absence must be independently observed after replacement.</summary>
    public ImmutableArray<int> ReplacedPrintedImageIds { get; init; } = [];
    /// <summary>Durable private allocation fence published only from an actual observed pre-admission rejection.</summary>
    public bool NoDispatchRejection { get; init; }
    /// <summary>Exact native ordinary/remainder main pointer; absent on older journals.</summary>
    public DocumentSaveExpectedMain? ReplacementMain { get; init; }
    /// <summary>Immutable private acquisition correlation; absent on historical/non-acquisition operations.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AcquisitionFingerprint { get; init; }
    /// <summary>Immutable protected original acquisition, independently validated by the configured Infrastructure owner.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? AcquisitionRecoveryEnvelope { get; init; }
    /// <summary>Bounded current-user protected original completion metadata; never a plaintext replayable request.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CompletionRecoveryEnvelope { get; init; }
    /// <summary>Durable native required-group attempt; an open fence forbids retry after uncertainty.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public Guid? CompletionAttemptId { get; init; }
    /// <summary>The attempt ended with known confirmed groups or a proven prewrite refusal.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CompletionAttemptClosed { get; init; }
    /// <summary>Original resource release remains discoverable even after business completion or proven abort.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CleanupPending { get; init; }
    /// <summary>Known pre-dispatch/proven-no-effects refusal, retained across restart and cleanup.</summary>
    /// <remarks>Absent on historical records; no reason is reconstructed for those entries. A safe closed
    /// code carries no provider text or private request data and grants no permission to redispatch.</remarks>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public DocumentSaveIssue? AbortIssue { get; init; }
    /// <summary>Receipt provenance; persisted before preparation and immutable across every phase.</summary>
    public required DocumentSaveBackend Backend { get; init; }
    /// <summary>Printed/original/main intent is safe scalar recovery evidence, not inferred from the saved caption.</summary>
    public required DocumentSaveExpectedImage ExpectedImage { get; init; }
}

/// <summary>Durable conditional phase storage used before dispatch, on response and at recovery startup.</summary>
public interface IDocumentSaveJournal
{
    /// <summary>Reads one exact operation; null permits first admission, not reuse of an aborted/completed ID.</summary>
    Task<DocumentSaveJournalEntry?> ReadAsync(Guid operationId, CancellationToken token);
    /// <summary>Writes/fsyncs a complete record if the previous revision matches; null is exclusive creation.</summary>
    /// <remarks>Return only after durable intent; failure forbids starting the server dispatch.</remarks>
    Task WriteAsync(DocumentSaveJournalEntry entry, long? expectedRevision, CancellationToken token);
    /// <summary>Returns a bounded set for startup/event/user recovery; incomplete records are never automatically executed.</summary>
    Task<ImmutableArray<DocumentSaveJournalEntry>> ReadPendingAsync(int maximum, CancellationToken token);
}

/// <summary>Observed one-shot response; only explicit ProvenNoEffects can reject a post-dispatch action.</summary>
public sealed record DocumentSaveDispatchResult(DocumentSaveIdentities? Identities, bool ProvenNoEffects);
/// <summary>Exact current authorized server metadata and independently inspected physical content result.</summary>
public sealed record DocumentSaveProbe(DocumentSaveIdentities Identities, int ArchiveId, DocumentSaveArtifact Artifact,
    bool ContentConfirmed, DocumentSaveRequiredSteps Completed, DocumentSaveBackend Backend,
    DocumentImageMetadata Image, int? MainImageId, DocumentPropertySnapshot Properties);

/// <summary>Original nontransactional archive-file boundary and exact-identity recovery.</summary>
/// <remarks>SQL adapter uses DataAccess INonTransactionalDatabaseExecutor once, without outer transaction/retry.
/// Native advertises its explicit legacy non-atomic replacement separately from simulator atomic capability.
/// All operations own finite dependency deadlines; cancellation/error after dispatch never proves no effects.</remarks>
public interface IDocumentSaveServer
{
    /// <summary>Dispatches exactly once after durable intent; result IDs still require an authorized physical probe.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage, CancellationToken token);
    /// <summary>Carries durable intent facts to the final provider check; existing non-native adapters retain their original dispatch.</summary>
    Task<DocumentSaveDispatchResult> DispatchAsync(DocumentSaveRequest request, DocumentSaveStage stage,
        DocumentSaveJournalEntry expected, CancellationToken token) => DispatchAsync(request, stage, token);
    /// <summary>Probes only known IDs with exact staged-content evidence; never searches by title, date or similar size.</summary>
    /// <remarks>Completed bits require exact confirmed completion evidence, never inference from the presence
    /// of arbitrary persons/links/fax rows. Restart without the private candidate requires a separately reviewed
    /// finalization action for unknown steps. Earlier confirmed bits cannot silently disappear from a valid probe.</remarks>
    Task<DocumentSaveProbe?> ProbeAsync(DocumentSaveJournalEntry entry, CancellationToken token);
}

/// <summary>Required completion through original persons/link/fax operations, separate from server-file writes.</summary>
/// <remarks>Preserves each original SQL operation, its parameters, results and transaction/effect boundaries.
/// Agent DIV decisions cannot combine these operations into a new database transaction. A failure can leave
/// partial confirmed effects; the coordinator retains the journal and probes rather than claiming rollback or retrying.</remarks>
public interface IDocumentSaveFinalization
{
    /// <summary>Rechecks current IDs/permissions and invokes original operations, returning only verified completed steps.</summary>
    /// <remarks>No invented outer transaction, EForm delete or master/native file action. No implicit retries;
    /// callers must reconcile partial completion after failure or cancellation. Original-boundary implementations
    /// throw DocumentSaveFinalizationException with earlier confirmed groups so the coordinator can journal them
    /// even after cancellation. Normal completion also preserves late-cancellation observations.</remarks>
    Task<DocumentSaveRequiredSteps> CompleteAsync(DocumentSaveRequest request, DocumentSaveProbe content, CancellationToken token);
}

/// <summary>Optional work/message/window/electronic-form actions after confirmed required completion.</summary>
public interface IDocumentSaveFollowUps
{
    /// <summary>Runs captured optional actions once after full completion/provenance validation; safe failures never resend content.</summary>
    /// <remarks>The completion contains actual IDs, exact required mask and backend. Native implementations must
    /// reject SimulatorArchive before any settings/Work/message effect; recovery never invokes this method.</remarks>
    Task<ImmutableArray<DocumentSaveIssue>> RunAsync(DocumentSaveRequest request, DocumentSaveResult completion, CancellationToken token);
}

/// <summary>Closed Application save failure without paths, properties, driver messages or document content.</summary>
/// <remarks>Used by preparation/admission adapters when the coordinator can report a precise safe issue.
/// This does not reinterpret an original SQL error, prove rollback or authorize retry after dispatch.</remarks>
public sealed class DocumentSaveOperationException : Exception
{
    /// <summary>Safe failure category; it never describes a successful save.</summary>
    public DocumentSaveIssue Issue { get; }

    /// <summary>Creates a non-sensitive application failure for an unavailable, busy or invalid save operation.</summary>
    public DocumentSaveOperationException(DocumentSaveIssue issue) : base("Document save operation did not complete.")
    {
        if (!Enum.IsDefined(issue) || issue == DocumentSaveIssue.None) throw new ArgumentOutOfRangeException(nameof(issue));
        Issue = issue;
    }
}

/// <summary>Failed original server operation that nevertheless returned actual positive output identities.</summary>
/// <remarks>Legacy DocImageInsert observes output IDs even when execution reports failure. A future native
/// adapter must preserve those observations without turning the original failure into successful dispatch.
/// The coordinator journals them and returns uncertainty; only separate authorized recovery may probe them.
/// No raw SQL error, parameter values, user content or inferred identity is carried here.</remarks>
public sealed class DocumentSaveDispatchException : Exception
{
    /// <summary>Actual observed output identities, never values guessed from properties or staging names.</summary>
    public DocumentSaveIdentities Identities { get; }

    /// <summary>Preserves positive IDs from a failed original RPC while keeping its failure outcome explicit.</summary>
    public DocumentSaveDispatchException(DocumentSaveIdentities identities) : base("Original document save operation failed with observed identities.")
    {
        ArgumentNullException.ThrowIfNull(identities); identities.Validate(); Identities = identities;
    }
}
