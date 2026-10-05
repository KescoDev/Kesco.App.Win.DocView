using System.Collections.Immutable;
using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class DocumentEditorViewModel
{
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
