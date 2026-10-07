using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class DocumentEditorViewModel
{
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
