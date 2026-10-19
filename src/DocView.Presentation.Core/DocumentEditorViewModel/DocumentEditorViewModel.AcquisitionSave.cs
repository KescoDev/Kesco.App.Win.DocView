using DocView.Application;
using DocView.Domain;

namespace DocView.Presentation.Core;

public sealed partial class DocumentEditorViewModel
{
    /// <summary>Фиксирует SaveAll точного текущего неархивированного черновика без подготовки байтов и изменения признака правок или истории.</summary>
    /// <remarks>Called on the view's serialized presentation context to open B13 new-document review.
    /// The original acquisition supplies defaults/association; preparation later rechecks source and revision
    /// in the shared owner queue. All included pages are captured in graph order; subsets are not implied by
    /// this view's selection. No source lease or archive baseline is manufactured or transferred.</remarks>
    public EditorAcquisitionSaveIntent CaptureAcquisitionSave()
    {
        if (!CanEdit || ArchiveKey is not null || AcquisitionSource is not { } source || State is not { } state ||
            view.Subscription.Current is not { IsClosed: false } publication ||
            publication.State.Availability != DocumentEditingAvailability.Available ||
            publication.State.Graph.Revision != state.Graph.Revision)
            throw new InvalidOperationException("Acquisition editing source is not available for this capture.");
        var selection = new DocumentSaveSelection(state.Graph.Format, [], []);
        _ = DocumentSaveGraphPolicy.Capture(state.Graph, selection);
        var capture = new EditorAcquisitionSaveIntent(new(view.DraftOwner.DraftId, state.Graph.Revision, source), selection);
        capture.Validate(); return capture;
    }
}
