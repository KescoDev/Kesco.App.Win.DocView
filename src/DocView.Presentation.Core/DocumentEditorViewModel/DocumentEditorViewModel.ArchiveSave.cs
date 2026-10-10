using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

/// <summary>Immutable metadata captured at Copy entry before any actor/source authority await.</summary>
/// <remarks>Bound to the exact view/draft/key/revision and window-local selected stable IDs.
/// This grants no source authority or preparation; fresh baseline and sole-consumer checks remain required.</remarks>
public sealed class EditorArchiveCopyCapture
{
    internal EditorArchiveCopyCapture(DocumentEditorViewModel owner, Guid draftId, DocumentEditingOwnerKey key,
        long revision, ImmutableArray<Guid> selectedPages, bool selectedOnly)
    { Owner = owner; DraftId = draftId; Key = key; Revision = revision; SelectedPageIds = selectedPages; SelectedOnly = selectedOnly; }
    internal DocumentEditorViewModel Owner { get; }
    /// <summary>Exact registered shared draft identity, independent of equal numeric archive IDs.</summary>
    public Guid DraftId { get; }
    /// <summary>Original source origin and image revision used for the fresh authority read.</summary>
    public DocumentEditingOwnerKey Key { get; }
    /// <summary>Graph version confirmed synchronously by the Copy caller.</summary>
    public long Revision { get; }
    /// <summary>Owned immutable copy of the original local selection, never a borrowed mutable set.</summary>
    public ImmutableArray<Guid> SelectedPageIds { get; }
    /// <summary>Original all/selected choice; a later selection cannot change it.</summary>
    public bool SelectedOnly { get; }
}

public sealed partial class DocumentEditorViewModel
{
    /// <summary>Captures exact Copy metadata synchronously on the serialized presentation context.</summary>
    public EditorArchiveCopyCapture CaptureArchiveCopy(bool selectedOnly)
    {
        if (!CanEdit || ArchiveKey is not { } key || State is not { } current || !IsRevisionCurrent(current.Graph.Revision))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        var selected = current.Graph.Pages.Where(page => selection.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
        if (selectedOnly && !current.Graph.Pages.Any(page => page.IsIncluded && selection.Contains(page.Id)))
            throw new DocumentSaveOperationException(DocumentSaveIssue.CapabilityUnavailable);
        return new(this, view.DraftOwner.DraftId, key, current.Graph.Revision, selected, selectedOnly);
    }

    /// <summary>After fresh reads, rejects any owner/key/revision/selection change rather than recapturing it.</summary>
    /// <remarks>The check and existing capture are synchronous; no dispatcher pumping or await separates them.
    /// Preparation still submits the resulting original revision to its one shared owner consumer.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSave(DocumentEditingAccess baseline, EditorArchiveCopyCapture expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        if (!ReferenceEquals(expected.Owner, this) || view.DraftOwner.DraftId != expected.DraftId || ArchiveKey != expected.Key ||
            !CanEdit || !IsRevisionCurrent(expected.Revision) || !selection.SetEquals(expected.SelectedPageIds))
            throw new DocumentSaveOperationException(DocumentSaveIssue.Conflict);
        return CaptureArchiveSave(baseline, expected.SelectedOnly);
    }

    /// <summary>Captures the page chooser's stable subset only while its exact editor revision is still published.</summary>
    /// <remarks>The desktop SavePart workflow calls this after the owned chooser closes. Page numbers
    /// were resolved by the chooser; this method never interprets them against a later reordered graph.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSubset(DocumentEditingAccess baseline, long sourceRevision,
        DocumentSaveSelection chosen)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        var capture = CaptureArchiveSave(baseline, selectedOnly: false);
        if (capture.Source.GraphRevision != sourceRevision || !chosen.RetainPageRemainder || chosen.Fragment is not null ||
            !chosen.ClientPageIndices.IsEmpty || chosen.EditingPages.IsEmpty)
            throw new InvalidOperationException("The selected page capture is no longer current.");
        var split = DocumentSaveGraphPolicy.CaptureSplit(State!.Graph, chosen);
        if (split.Remainder is null) throw new ArgumentException("Choose a proper page subset.");
        var result = capture with { Selection = chosen with { EditingPages = split.Selected.Pages.Select(page => page.Id).ToImmutableArray() } };
        result.Validate(); return result;
    }

    /// <summary>Captures all included pages, selected included pages or one exact source-space fragment for B13 review.</summary>
    /// <remarks>Composition obtains a fresh Application editing baseline matching this owner's original image.
    /// This synchronous presentation-context capture contains metadata only. Graph-order selection is stable;
    /// a delayed crop from another revision/page is rejected. Actual registry preparation rechecks authority and
    /// revision in its sole consumer. No pixels, file, history, checkpoint or remainder mutation is created.</remarks>
    public EditorArchiveSaveIntent CaptureArchiveSave(DocumentEditingAccess baseline, bool selectedOnly,
        EditorCropIntent? fragment = null, bool retainPageRemainder = false)
    {
        ArgumentNullException.ThrowIfNull(baseline);
        if (!CanEdit || ArchiveKey is not { } key || State is not { } current || view.Subscription.Current is not { IsClosed: false } publication ||
            publication.State.Availability != DocumentEditingAvailability.Available || publication.State.Graph.Revision != current.Graph.Revision ||
            baseline.Origin != key.Origin || baseline.Image != key.Image ||
            baseline.Properties.DocumentId != key.Image.DocumentId)
            throw new InvalidOperationException("Editing source is not available for this capture.");
        ImmutableArray<Guid> ids = [];
        if (fragment is { } crop)
        {
            if (crop.Revision != current.Graph.Revision || ActivePage is not { IsIncluded: true } page ||
                page.Id != crop.Page || !page.Geometry.AllowsCrop(crop.SourceBounds))
                throw new ArgumentException("Stale source fragment.");
            ids = [crop.Page];
        }
        else if (selectedOnly)
        {
            ids = current.Graph.Pages.Where(page => page.IsIncluded && selection.Contains(page.Id)).Select(page => page.Id).ToImmutableArray();
            if (ids.IsEmpty) throw new ArgumentException("No included pages selected.");
        }
        var output = new DocumentSaveSelection(current.Graph.Format, ids, [], Fragment: fragment?.SourceBounds)
        { RetainPageRemainder = retainPageRemainder };
        _ = DocumentSaveGraphPolicy.Capture(current.Graph, output);
        var capture = new EditorArchiveSaveIntent(new(view.DraftOwner.DraftId, current.Graph.Revision, baseline), output);
        capture.Validate(); return capture;
    }
}
