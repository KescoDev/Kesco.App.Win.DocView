using System.Collections.Immutable;
using DocView.Domain;
using DocView.Imaging.Contracts;

namespace DocView.Application;

/// <summary>Opaque user-approved local import; only the technical provider resolves it to a file.</summary>
/// <remarks>Selection grants no database authority. The picker/provider owns its finite lifetime and must
/// not treat an arbitrary browser value or page ID as a filesystem path.</remarks>
public sealed record EditingImportSelection(Guid Id);

/// <summary>Lifetime of an explicit local import registration, without revealing a filesystem path.</summary>
/// <remarks>The desktop picker owns this value until its observed insert command finishes. Disposal
/// unregisters an unused token only; it never deletes the user's file or an Application-owned import lease.</remarks>
public interface IEditingImportRegistration : IDisposable
{
    /// <summary>One-shot selection passed to the isolated artifact provider through InsertEditingPages.</summary>
    EditingImportSelection Selection { get; }
}

/// <summary>Inspected immutable working source or output owned by exactly one Application artifact owner.</summary>
/// <remarks>Implementations own private files/streams/native workers; the Application borrows metadata only.
/// NativePages are normalized top-left extents, raster/TIFF pixels with optional independent DPI or PDF points at 72 DPI.
/// The adapter must retain the original orientation/boxes needed to map these units back during writing.
/// Editing sessions own borrowed preparation outputs; B13's separate preparation owner retains transferred
/// save outputs until a proven abort or required completion. ViewModels never own either lease.
/// SHA256 is integrity evidence, never logged content. Disposal has a finite adapter deadline, drains all
/// readers and deletes only its own uncommitted private files. No source archive file may be overwritten.</remarks>
public interface IEditingArtifactLease : IAsyncDisposable
{
    /// <summary>Stable opaque source identity used by page graph and history; never a path.</summary>
    Guid Id { get; }
    /// <summary>Bounded inspected page metadata, without eager raster/thumbnail buffers.</summary>
    ImmutableArray<EditingPageGeometry> NativePages { get; }
    /// <summary>Initial supported output choice; imported raster formats normally choose TIFF.</summary>
    EditingOutputFormat PreferredOutput { get; }
    /// <summary>Length of the inspected immutable working snapshot, not an output estimate.</summary>
    long Bytes { get; }
    /// <summary>Exactly 64 hexadecimal SHA-256 characters for this lease's private source snapshot.</summary>
    string Sha256 { get; }
}

/// <summary>Working-copy preparation and local imports, isolated from business/page state.</summary>
/// <remarks>Each successful call transfers one lease to the caller. Failure/cancellation cleans its own
/// partial snapshot and returns no lease. Copy and inspection must be asynchronous/worker-isolated with
/// finite deadlines and bounded buffers; metadata inspection never rasterizes every page.</remarks>
public interface IEditingArtifactProvider
{
    /// <summary>Copies and inspects the exact authorized archive source without modifying the original.</summary>
    /// <remarks>Application rechecks the database baseline after preparation; this method does not grant save permission.</remarks>
    Task<IEditingArtifactLease> OpenSourceAsync(DocumentEditingAccess access, CancellationToken token);
    /// <summary>Consumes an explicit picker selection and prepares one immutable imported source.</summary>
    Task<IEditingArtifactLease> OpenImportAsync(EditingImportSelection selection, CancellationToken token);
}

/// <summary>Bounded native preview from an immutable editing source; original archive content remains read-only.</summary>
/// <remarks>Application revalidates authority before/after this call. Adapter accepts only its own borrowed lease,
/// resolves opaque identity privately and owns/cancels/drains its process/read registration. One successful result
/// transfers only a bounded BGRA display buffer; Application may retain/borrow it as immutable cached pixels.
/// Consumers must not mutate the returned Pixels. This is not encoded output or a persistence receipt.</remarks>
public interface IEditingArtifactRenderer
{
    /// <summary>Renders one original native page with physical crop/flips/rotation, never the entire document.</summary>
    /// <remarks>Annotations is detached current state when hydrated. A modified layer set must be rendered faithfully
    /// or explicitly rejected; returning unedited source pixels as a successful draft rendition is forbidden.
    /// AnnotationView is window-local captured visibility only; it never changes output/removal or authority.</remarks>
    Task<PageFrame> RenderAsync(IEditingArtifactLease source, EditingPage page, EditingPageAnnotations? annotations, EditingAnnotationView annotationView,
        int maxWidth, int maxHeight, CancellationToken token);
}

/// <summary>Optional physical-evidence contract for reuse of private draft pixels; absence means no cache admission.</summary>
public interface IEditingArtifactCacheValidator
{
    /// <summary>Confirms the exact active immutable lease's source seal under adapter-owned reader lifetime and a finite caller deadline.</summary>
    /// <remarks>Never grants current DB authority. Return false for unknown/platform-unsupported evidence;
    /// propagate cancellation and errors. Caller owns the lease throughout rendering/publication and rechecks
    /// authorization independently. Implementations must not infer a seal solely from a filename or old hash.</remarks>
    Task<bool> IsCacheSourceCurrentAsync(IEditingArtifactLease source, CancellationToken token);
}

/// <summary>Captured typed request to the single editing consumer; it contains no callbacks or UI objects.</summary>
public abstract record EditingRequest;
/// <summary>Reads private graph state without fetching pixels or granting current permissions.</summary>
public sealed record ReadEditingState : EditingRequest;
/// <summary>Prepares only visible physical page rotations in the same owned serial queue.</summary>
public sealed record PrepareEditingThumbnails(ImmutableArray<Guid> Pages, long ExpectedRevision, bool Refresh = false) : EditingRequest, IEditingRevisionRequest;
/// <summary>Checks for revocation/external changes without mutating the page graph.</summary>
public sealed record RevalidateEditing : EditingRequest
{
    /// <summary>Explicit refresh/document-content hints invalidate sparse rotations; message-only hints keep base pixels.</summary>
    public bool RefreshThumbnails { get; init; } = true;
}
/// <summary>Exact graph/page preview; a changed revision is rejected before pixels can be published.</summary>
public sealed record RenderEditingPage(Guid Page, long ExpectedRevision, int MaxWidth, int MaxHeight, EditingAnnotationView? AnnotationView = null,
    DocumentRenderPurpose Purpose = DocumentRenderPurpose.Page) : EditingRequest, IEditingRevisionRequest
{
    /// <summary>Optional source-native detail crop inside the graph crop; does not mutate page state or output.</summary>
    public EditingRectangle? SourceRegion { get; init; }
    /// <summary>Explicit user refresh bypasses rendition reuse without weakening source checks.</summary>
    public bool ForceRefresh { get; init; }
}
/// <summary>Physical quarter-turn batch, distinct from preview view rotation.</summary>
public sealed record RotateEditingPages(ImmutableArray<Guid> Pages, int ClockwiseQuarterTurns) : EditingRequest;
/// <summary>Toggles original horizontal axes for one whole selected-page action.</summary>
public sealed record FlipEditingPagesHorizontal(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Toggles original vertical axes for one whole selected-page action.</summary>
public sealed record FlipEditingPagesVertical(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Sets a source rectangle only for the exact graph revision used by the displayed selection (DIV-105).</summary>
/// <remarks>The single-writer session rejects stale capture before mutation; caller must recapture after
/// another view changes the graph. Source units/integral raster rules remain Domain-owned, without dispatch rounding.</remarks>
public sealed record CropEditingPage(Guid Page, long ExpectedRevision, EditingRectangle Crop) : EditingRequest, IEditingRevisionRequest;
/// <summary>Restores original source bounds, retaining orientation and colour.</summary>
public sealed record UncropEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Excludes selected pages from output, including an allowed reversible empty graph.</summary>
public sealed record DeleteEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Reincludes soft-deleted pages in their retained positions.</summary>
public sealed record RestoreEditingPages(ImmutableArray<Guid> Pages) : EditingRequest;
/// <summary>Swaps an included page with the adjacent included page in the chosen direction.</summary>
public sealed record ShiftEditingPage(Guid Page, int Direction) : EditingRequest;
/// <summary>Explicit conversion intent; preparation must separately validate fidelity/capability.</summary>
public sealed record ColorEditingPages(ImmutableArray<Guid> Pages, EditingColorMode Color) : EditingRequest;
/// <summary>Undoable stored output choice; it does not create or publish a file.</summary>
public sealed record ChangeEditingOutput(EditingOutputFormat Format) : EditingRequest;
/// <summary>One captured checked settings batch and document format; stale revision cannot retarget dialog confirmation.</summary>
/// <remarks>Handled by the same access-checked single-writer queue and Domain page/history delta. This does not
/// prepare/persist a file or apply options to any other document owner; no checked value may be inferred from null.</remarks>
public sealed record ApplyEditingOutputOptions(ImmutableArray<Guid> Pages, long ExpectedRevision,
    EditingOutputOptions Options) : EditingRequest, IEditingRevisionRequest;
/// <summary>Prepares a captured local import and inserts its selected source indices as one whole action.</summary>
/// <remarks>Indices are zero-based, unique and retained in the captured user order; empty means all inspected pages.
/// The provider selection remains opaque. A failed/denied insertion releases only the newly prepared lease.</remarks>
public sealed record InsertEditingPages(EditingImportSelection Source, ImmutableArray<int> SourceIndices, Guid? Before = null) : EditingRequest;
/// <summary>Reverts one retained whole action after checking current physical-edit permission.</summary>
public sealed record UndoEditing : EditingRequest;
/// <summary>Replays one retained whole action after checking current physical-edit permission.</summary>
public sealed record RedoEditing : EditingRequest;

/// <summary>Registry-only conditional admission close, serialized with accepted mutations rather than racing a snapshot read.</summary>
internal sealed record CloseEditingOwner(long ExpectedRevision, bool DiscardDraft) : EditingRequest;

/// <summary>Accepted request outcome; private graph mutation and server persistence are deliberately separate.</summary>
public enum EditingRequestOutcome
{
    /// <summary>The graph changed; cancellation after the apply point cannot report that nothing happened.</summary>
    Applied,
    /// <summary>The graph did not change, including a state read and an equivalent operation.</summary>
    Unchanged,
    /// <summary>Current source baseline/capability disallows further mutations; retain the draft.</summary>
    Unavailable,
    /// <summary>The graph changed since a close/discard review; ask for a new decision without discarding it.</summary>
    StateChanged,
    /// <summary>A dirty owner requires explicit save/discard/cancel; close was not accepted.</summary>
    DraftDecisionRequired,
    /// <summary>The bounded queue is full; the request was never accepted.</summary>
    Busy,
    /// <summary>User cancellation was observed before any graph mutation.</summary>
    Cancelled,
    /// <summary>A finite operation deadline expired before graph mutation.</summary>
    TimedOut,
    /// <summary>The owner is closing/closed; the request did not mutate the graph.</summary>
    Closed,
    /// <summary>Malformed input or a dependency failure left the graph unchanged.</summary>
    Failed
}

/// <summary>Detached private draft plus current availability; neither field is a server save receipt.</summary>
public sealed record DocumentEditingViewSnapshot(DocumentEditingSnapshot Graph, DocumentEditingAvailability Availability);
/// <summary>Completion of one owned queue request; a safe error omits filenames, content and provider details.</summary>
/// <remarks>Rejected queue requests may have no snapshot. Consumers retain their last known state in that case.</remarks>
/// <param name="Outcome">Actual apply/rejection result; cancellation after apply cannot claim no mutation.</param>
/// <param name="State">Detached private metadata at this queue position, when available.</param>
/// <param name="Error">Sanitized user-facing refusal/failure text, without provider/content details.</param>
/// <param name="StateVersion">Local publication version shared with view notifications; not database/save authority.</param>
/// <param name="Rendered">Borrowed immutable display buffer only for a successful authorized render; never included in view-state broadcasts.</param>
/// <param name="Prepared">Opaque native preparation descriptor; the session retains the file lease and dirty state.</param>
public sealed record EditingRequestResult(EditingRequestOutcome Outcome, DocumentEditingViewSnapshot? State = null, string? Error = null,
    long StateVersion = 0, EditingRenderedPage? Rendered = null, EditingPreparedOutput? Prepared = null)
{
    /// <summary>Independent exact editor output-copy source, transferred only to an explicit output consumer.</summary>
    public EditingOutputCopyCapture? OutputCopy { get; init; }
    /// <summary>Bounded thumbnail admission facts; private completion only, never graph notifications.</summary>
    public EditingThumbnailFailure? ThumbnailFailure { get; init; }
    /// <summary>Complete private metadata-only group read; null means unavailable/unrequested, never an empty successful catalog.</summary>
    /// <remarks>Labels are document content and never enter state broadcasts, operational logs or write permission decisions.</remarks>
    public ImmutableHashSet<string>? AnnotationGroups { get; init; }
    /// <summary>Private registry-to-session completion; never part of a view notification or a general UI request.</summary>
    internal DocumentStampCommitResult? StampCommit { get; init; }
    /// <summary>Internal B13 result; the preparation receiver already owns this lease, which never enters view broadcasts.</summary>
    internal IEditingArtifactLease? SavePrepared { get; init; }
    internal IEditingArtifactLease? DownloadPrepared { get; init; }
    internal byte[]? StampCrop { get; init; }
    /// <summary>Closed internal preparation failure, never a raw provider message or changed SQL error contract.</summary>
    internal DocumentSaveIssue? SaveIssue { get; init; }
}

/// <summary>Safe retry policy, without decoder text, paths or original pixels.</summary>
public sealed record EditingThumbnailFailure(string Code, bool Terminal, bool ArtifactWide)
{
    /// <summary>Classifies only stable typed refusals. Unknown/transport failures remain transient.</summary>
    public static EditingThumbnailFailure Classify(Exception error) => error switch
    {
        ThumbnailRenderException { Code: "IntegrityViolation" or "AccessDenied" } value => new(value.Code, true, true),
        ThumbnailRenderException { Code: "UnsupportedContent" or "Unsupported" or "PageRange" } value => new(value.Code, true, false),
        InvalidDataException => new("InvalidFrameOrAcknowledgement", true, true),
        NotSupportedException => new("UnsupportedRenderer", true, true),
        _ => new("TransientFailure", false, false)
    };
}

/// <summary>One authorized draft preview, bound to stable page identity and exact local graph revision.</summary>
/// <remarks>Caller borrows immutable pixels; an enabled bounded cache may retain the same buffer. Frame.PageCount describes its source artifact, while IncludedPages describes
/// the output draft. Geometry uses the cropped/oriented native units; pixels never constitute saved content.</remarks>
public sealed record EditingRenderedPage(Guid Page, long GraphRevision, int IncludedPages, EditingPageGeometry Geometry, PageFrame Frame)
{
    /// <summary>Accepted source-native detail crop; null denotes the ordinary full-page overview.</summary>
    public EditingRectangle? SourceRegion { get; init; }
}
