using System.Collections.Immutable;
using DocView.Domain;

namespace DocView.Application;

/// <summary>Selected-page annotation inspection behind the native/artifact boundary.</summary>
/// <remarks>Application borrows the lease and awaits one bounded cancellable call away from the UI. The adapter
/// owns/drains native readers/workers. Result contains only portable metadata, no tag/DIB buffers, handles or
/// paths. Unavailable/oversized/incomplete content is explicit opaque metadata or a safe failure, never an
/// invented empty page. Reading grants no current write permission or output/render capability.</remarks>
public interface IEditingArtifactAnnotationReader
{
    /// <summary>Inspects only this original native page while the owned immutable source remains borrowed.</summary>
    Task<EditingAnnotationInspection> ReadAnnotationsAsync(IEditingArtifactLease source, EditingPage page, CancellationToken token);
}

/// <summary>Explicit metadata-only group catalog of one borrowed artifact, with hydrated source labels validated separately.</summary>
/// <remarks>Used only by the document-wide visibility dialog, never by viewport prefetch. Includes recoverable
/// deleted pages; Application substitutes current hydrated marks instead of collecting their source labels. Provider owns bounded native IO,
/// cancellation/deadline, complete-result validation and readers; no pixel, text or resource ownership transfers.</remarks>
public interface IEditingArtifactAnnotationGroupReader
{
    /// <summary>Returns all distinct nonempty ordinal author labels, or fails without transferring a partial catalog.</summary>
    /// <param name="source">Borrowed immutable artifact; its owner retains and drains file/native lifetime.</param>
    /// <param name="pages">Captured graph pages from this artifact, including recoverable excluded pages.</param>
    /// <param name="hydratedPages">Source labels on these IDs are validated but not collected; Application uses current draft marks instead.</param>
    /// <param name="token">Owner/caller deadline and cancellation; no partial result transfers on cancellation.</param>
    Task<ImmutableHashSet<string>> ReadAnnotationGroupsAsync(IEditingArtifactLease source, ImmutableArray<EditingPage> pages,
        ImmutableHashSet<Guid> hydratedPages, CancellationToken token);
}

/// <summary>Authenticated current employee label used for source-compatible annotation attribution.</summary>
/// <remarks>Group is the Russian short name (legacy Employee.ShortName), not a secret/capability. It must never
/// be logged. Substitution and work-folder ownership do not change this actor. Missing identity denies an edit.</remarks>
public sealed record EditingAnnotationAuthor(int EmployeeId, string? Group);

/// <summary>Current authenticated annotation author, separate from view filter/group strings supplied by UI.</summary>
/// <remarks>Provider uses the authenticated session, no UI-selected employee. Application owns each returned
/// task and finite deadline, does not capture a Dispatcher, and rechecks image permissions after this read.</remarks>
public interface IEditingAnnotationAuthorReader
{
    /// <summary>Returns the authenticated actor, or null when that session has no valid employee identity.</summary>
    Task<EditingAnnotationAuthor?> ReadCurrentAnnotationAuthorAsync(CancellationToken token);
}

/// <summary>Captured local graph revision required by dialog/layer actions; it is not a database revision.</summary>
public interface IEditingRevisionRequest
{
    /// <summary>Rejects a stale dialog/action before it can replace a newer mark or select a different source.</summary>
    long ExpectedRevision { get; }
}

/// <summary>Lazy selected-page inspection without dirty/undo mutation; source bytes remain in the owned artifact.</summary>
public sealed record ReadEditingAnnotations(Guid Page, long ExpectedRevision) : EditingRequest, IEditingRevisionRequest;
/// <summary>Explicit full-document group read serialized with edit/import/history; does not hydrate pages or alter graph revision.</summary>
public sealed record ReadEditingAnnotationGroups(long ExpectedRevision) : EditingRequest, IEditingRevisionRequest;
/// <summary>Explicit new authoring metadata; Application supplies the current group, never authority from UI text.</summary>
public sealed record AddEditingAnnotation(Guid Page, long ExpectedRevision, EditingAnnotation Mark) : EditingRequest, IEditingRevisionRequest;
/// <summary>Complete confirmed style edit; captured revision prevents overwriting another window's action.</summary>
public sealed record EditEditingAnnotation(Guid Page, long ExpectedRevision, EditingAnnotation Mark) : EditingRequest, IEditingRevisionRequest;
/// <summary>Moves/resizes a known annotation in original units, preserving its author group.</summary>
public sealed record MoveEditingAnnotation(Guid Page, long ExpectedRevision, Guid Mark, EditingRectangle Bounds) : EditingRequest, IEditingRevisionRequest;
/// <summary>Explicit reversible removal, unrelated to viewer visibility.</summary>
public sealed record RemoveEditingAnnotations(Guid Page, long ExpectedRevision, ImmutableArray<Guid> Marks) : EditingRequest, IEditingRevisionRequest;
/// <summary>One selected-page batch sets annotation output intent; no file is written or layer silently filtered.</summary>
public sealed record ChangeEditingAnnotationOutput(ImmutableArray<Guid> Pages, EditingAnnotationOutput Output) : EditingRequest;
/// <summary>One selected-page batch chooses stamp Burn/Remove, without pretending to change DB stamp rows.</summary>
public sealed record ChangeEditingStampOutput(ImmutableArray<Guid> Pages, EditingStampOutput Output) : EditingRequest;
