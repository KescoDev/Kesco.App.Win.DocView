using System.Collections.Immutable;

namespace DocView.Domain;

/// <summary>Receipt provenance; a simulated archive is never authority to checkpoint a real database source.</summary>
public enum DocumentSaveBackend
{
    /// <summary>Verified original production-compatible archive/provider contract.</summary>
    NativeArchive,
    /// <summary>Explicit standalone test archive; no production database/filesystem parity.</summary>
    SimulatorArchive
}

/// <summary>Explicit archive-file action selected during review; replacement never becomes an implicit new version.</summary>
/// <remarks>Move and electronic-form mutation have different source protocols and are not file-save modes.</remarks>
public enum DocumentSaveMode
{
    /// <summary>Create a document with its first inspected PDF/TIFF rendition.</summary>
    NewDocument,
    /// <summary>Add another rendition to an existing authorized document.</summary>
    NewImage,
    /// <summary>Replace the captured rendition using the backend's explicit atomic or legacy non-atomic capability.</summary>
    ReplaceImage,
    /// <summary>Add an image associated with the selected current printed form.</summary>
    PrintedForm,
    /// <summary>Copy an authorized source to an explicitly selected destination document.</summary>
    CopyImage
}

/// <summary>Detached archive target and property/person choices; captions and paths are never identity.</summary>
/// <remarks>Used by B13 review/orchestration. Provider normalization and permission remain server-owned.
/// All confirmations belong to this immutable candidate, not a later edited dialog.</remarks>
public sealed record DocumentSaveIntent(DocumentSaveMode Mode, int ArchiveId, int? DocumentId, int? ImageId,
    int? PrintedFormId, bool MakeMain, int? OriginalStorageId, DocumentPropertyDraft Properties)
{
    /// <summary>Rejects impossible target combinations before any artifact or server mutation is admitted.</summary>
    public void Validate()
    {
        ArgumentNullException.ThrowIfNull(Properties);
        if (!Enum.IsDefined(Mode) || ArchiveId <= 0 || DocumentId is <= 0 || ImageId is <= 0 ||
            PrintedFormId is <= 0 || OriginalStorageId is <= 0 || Properties.Values is null ||
            Properties.Values.TypeId <= 0 || Properties.Values.Name is null || Properties.Values.Name.Length > 100 ||
            Properties.Values.Number is null || Properties.Values.Number.Length > 50 ||
            Properties.Values.Description is null || Properties.Values.Description.Length > 500 ||
            Properties.Values.Date is { Year: < 1753 } ||
            Properties.EditablePersonIds.IsDefault || Mode != DocumentSaveMode.ReplaceImage && Properties.EditablePersonIds.IsEmpty ||
            Properties.EditablePersonIds.Length > 1024 ||
            Properties.EditablePersonIds.Any(id => id <= 0) ||
            Properties.EditablePersonIds.Distinct().Count() != Properties.EditablePersonIds.Length ||
            (Mode == DocumentSaveMode.NewDocument ? DocumentId is not null : DocumentId is null) ||
            (Mode == DocumentSaveMode.ReplaceImage ? ImageId is null : ImageId is not null) ||
            (Mode == DocumentSaveMode.PrintedForm ? PrintedFormId is null : PrintedFormId is not null))
            throw new ArgumentException("Invalid archive save target.");
    }
}

/// <summary>Inspected closed working-file evidence; an opaque token is not permission or a saved-document receipt.</summary>
/// <remarks>Technical adapter owns resolution/lifetime. SHA256 is private integrity evidence and must never be logged.
/// Only TIF/PDF output may cross this boundary; other local formats are converted during preparation.</remarks>
public sealed record DocumentSaveArtifact(Guid Token, EditingOutputFormat Format, int Pages, long Bytes, string Sha256)
{
    /// <summary>Keeps the private document fingerprint out of accidental record interpolation.</summary>
    public override string ToString() => nameof(DocumentSaveArtifact);
    /// <summary>Validates finite scalar facts without opening, trusting a suffix or buffering a file.</summary>
    public void Validate()
    {
        if (Token == Guid.Empty || !Enum.IsDefined(Format) || Pages <= 0 || Pages > DocumentEditingState.MaximumPages ||
            Bytes is <= 0 or > 1024L * 1024 * 1024 || Sha256 is null || Sha256.Length != 64 || Sha256.Any(c => !char.IsAsciiHexDigit(c)))
            throw new ArgumentException("Invalid inspected save artifact.");
    }
}

/// <summary>Explicit source-page/output capture; empty page arrays mean all included pages of the captured source revision.</summary>
/// <remarks>Editing IDs and client zero-based indices are different identity spaces. A fragment is native coordinates
/// for exactly one captured page; the preparation adapter checks that page's geometry before any output.</remarks>
public sealed record DocumentSaveSelection(EditingOutputFormat Format, ImmutableArray<Guid> EditingPages,
    ImmutableArray<int> ClientPageIndices, EditingOutputOptions? Options = null, EditingRectangle? Fragment = null)
{
    /// <summary>Requests an independently owned included-page remainder for the source SavePart continuation.</summary>
    /// <remarks>Only an explicit editing-page subset supports this choice. It grants no replacement,
    /// checkpoint or source cleanup authority; the Application owner retains the output separately.</remarks>
    public bool RetainPageRemainder { get; init; }

    /// <summary>Rejects malformed, ambiguous or unbounded selection without guessing page numbers or crop units.</summary>
    public void Validate()
    {
        if (!Enum.IsDefined(Format) || EditingPages.IsDefault || ClientPageIndices.IsDefault ||
            EditingPages.Length > DocumentEditingState.MaximumPages || ClientPageIndices.Length > DocumentEditingState.MaximumPages ||
            !EditingPages.IsEmpty && !ClientPageIndices.IsEmpty ||
            RetainPageRemainder && (EditingPages.IsEmpty || !ClientPageIndices.IsEmpty || Fragment is not null) ||
            EditingPages.Any(id => id == Guid.Empty) ||
            EditingPages.Distinct().Count() != EditingPages.Length || ClientPageIndices.Any(index => index < 0) ||
            ClientPageIndices.Distinct().Count() != ClientPageIndices.Length ||
            Options?.Format is { } chosen && chosen != Format ||
            Fragment is { } crop && (!crop.IsFinite || crop.X < 0 || crop.Y < 0 || crop.Width <= 0 || crop.Height <= 0 ||
                EditingPages.Length + ClientPageIndices.Length != 1))
            throw new ArgumentException("Invalid captured save output.");
        Options?.Validate();
    }
}

/// <summary>Non-sensitive required image facts retained for exact recovery after the PII-bearing draft is gone.</summary>
/// <remarks>MakeMain=false is not a request to remove an existing main pointer. Original server selects the first
/// image when no main exists; a new document must therefore have its returned first image as main.</remarks>
public sealed record DocumentSaveExpectedImage(int? PrintedFormId, int OriginalStorageId, bool MustBeMain)
{
    /// <summary>Checks scalar reference identities without accepting negative storage or zero printed-form placeholders.</summary>
    public void Validate()
    {
        if (PrintedFormId is <= 0 || OriginalStorageId < 0) throw new ArgumentException("Invalid expected image facts.");
    }
}

/// <summary>Actual server identities, obtained from a response or explicit exact-identity reconciliation.</summary>
public sealed record DocumentSaveIdentities(int DocumentId, int ImageId)
{
    /// <summary>Never accepts zero placeholders, guesses or negative IDs as canonical saved objects.</summary>
    public void Validate()
    {
        if (DocumentId <= 0 || ImageId <= 0) throw new ArgumentException("Invalid saved identities.");
    }
}

/// <summary>Required DB-only completion separate from the nontransactional server-file dispatch.</summary>
[Flags]
public enum DocumentSaveRequiredSteps
{
    /// <summary>No additional steps were requested.</summary>
    None = 0,
    /// <summary>Canonical reviewed metadata and editable person roles.</summary>
    PropertiesAndPersons = 1,
    /// <summary>Explicit validated links associated with this save.</summary>
    Links = 2,
    /// <summary>Conditional association to the captured incoming/outgoing fax identity.</summary>
    FaxAssociation = 4
}

/// <summary>Durable phase evidence; later phases do not imply cross-database/filesystem atomicity.</summary>
public enum DocumentSavePhase
{
    /// <summary>Owned operation exists; dispatch has not been admitted.</summary>
    Accepted,
    /// <summary>Independent preparation/reopen succeeded.</summary>
    Prepared,
    /// <summary>Closed, hash-verified archive Temp file is registered.</summary>
    Staged,
    /// <summary>Durable intent precedes the one server dispatch; crash from here forbids automatic resend.</summary>
    DispatchIntent,
    /// <summary>Actual returned identities are durable; content is not yet verified.</summary>
    ServerReturned,
    /// <summary>Exact authorized metadata and independently inspected physical content agree.</summary>
    ContentConfirmed,
    /// <summary>Required DB-only steps have an actual conditional receipt.</summary>
    Finalized,
    /// <summary>Confirmed required completion was recorded before owned staging cleanup.</summary>
    Completed,
    /// <summary>Pre-dispatch cancellation/rejection finished; no dispatch is permitted for this operation ID.</summary>
    Aborted
}

/// <summary>Truthful user result for a file-save attempt; uncertainty retains recovery ownership.</summary>
public enum DocumentSaveOutcome
{
    /// <summary>Not admitted, cancelled before dispatch, or queue busy; no server effects.</summary>
    NotStarted,
    /// <summary>Review/capability/current authority rejected the action before dispatch.</summary>
    Rejected,
    /// <summary>Confirmed content; inspect required completion before claiming the whole user action succeeded.</summary>
    Committed,
    /// <summary>Dispatch may have effects, but exact content or required completion is unconfirmed.</summary>
    OutcomeUnknown
}

/// <summary>Closed reason codes for safe UI/logging; raw provider exceptions and private values never become diagnostics.</summary>
public enum DocumentSaveIssue
{
    /// <summary>No unavailable dependency or conflict was reported.</summary>
    None,
    /// <summary>Explicit required confirmations or current property facts need review.</summary>
    ReviewRequired,
    /// <summary>Current actor/read-origin/target permission was denied.</summary>
    Denied,
    /// <summary>Captured source or destination baseline changed.</summary>
    Conflict,
    /// <summary>Server file/native or required atomic replacement contract is unavailable.</summary>
    CapabilityUnavailable,
    /// <summary>Bounded operation capacity is exhausted.</summary>
    Busy,
    /// <summary>Caller cancelled before an observed completion.</summary>
    Cancelled,
    /// <summary>Operation deadline elapsed.</summary>
    TimedOut,
    /// <summary>Inspected output and physical/server receipt do not agree.</summary>
    InvalidReceipt,
    /// <summary>Private recovery journal could not durably record its phase.</summary>
    JournalUnavailable,
    /// <summary>One or more original required metadata/person/link/fax operations lack a confirmed receipt.</summary>
    FinalizationIncomplete,
    /// <summary>Only an explicit operator reconciliation can identify the result of a lost response.</summary>
    ReconciliationRequired,
    /// <summary>Dependency failed; no private details are exposed.</summary>
    DependencyFailed,
    /// <summary>The exact original query input/result cannot fit the documented client/server read boundary.</summary>
    CriteriaCapacityExceeded
}

/// <summary>Canonical save result used by Presentation and the future editor checkpoint guard.</summary>
/// <remarks>Only CanCheckpointNativeSource permits resetting a native draft or releasing its acquisition source.
/// IsComplete can also describe a standalone simulator result. Optional workflow failures remain
/// separate and never authorize resending content. Artifact creation or a returned row ID alone cannot complete it.</remarks>
public sealed record DocumentSaveResult(Guid OperationId, DocumentSaveOutcome Outcome, DocumentSavePhase Phase,
    DocumentSaveIdentities? Identities, DocumentSaveRequiredSteps Required, DocumentSaveRequiredSteps Completed,
    DocumentSaveIssue Issue, ImmutableArray<DocumentSaveIssue> FollowUpIssues)
{
    /// <summary>Confirmed business outcome does not prove release; true retains the original owner for explicit cleanup/recovery.</summary>
    public bool CleanupRequired { get; init; }
    /// <summary>Explicit provenance, pinned at admission and preserved in recovery.</summary>
    public DocumentSaveBackend Backend { get; init; }
    /// <summary>All required steps and physical content are confirmed; optional follow-up errors do not undo this fact.</summary>
    public bool IsComplete => Outcome == DocumentSaveOutcome.Committed && Phase == DocumentSavePhase.Completed &&
        Identities is { DocumentId: > 0, ImageId: > 0 } && (Completed & Required) == Required;
    /// <summary>A simulator success cannot clear a native SQL/archive draft or release its acquisition source.</summary>
    public bool CanCheckpointNativeSource => IsComplete && Backend == DocumentSaveBackend.NativeArchive;
}
